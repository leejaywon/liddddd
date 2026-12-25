import AppKit
import LidddddCore

extension MenuController {
  static let stopFailure = "The helper could not stop Liddddd."

  @objc func start() {
    guard state == .off, beginOperation() else { return }
    helperClient.start(duration: AppPreferences.duration, batteryFloor: AppPreferences.batteryFloor) {
      [weak self] result in
      self?.completeStartStop(result, fallback: "The helper could not start Liddddd.")
    }
  }

  @objc func stop() {
    guard state == .on, beginOperation() else { return }
    helperClient.stop { [weak self] result in
      self?.completeStartStop(result, fallback: Self.stopFailure)
    }
  }

  // Show a failure in the menu, which stays open after Start and Stop.
  private func completeStartStop(_ result: Result<HelperReply, Error>, fallback: String) {
    switch result {
    case .success(let reply):
      apply(reply)
      if !reply.success { startStopError = reply.message ?? fallback }
      finishOperation()
    case .failure(let error):
      let identified = applyConnectionIssue(error)
      if !identified { startStopError = error.localizedDescription }
      finishOperation()
      if !identified { refreshAvailability() }
    }
  }

  @objc func restoreNormalSleep() {
    guard state == .external, beginOperation() else { return }
    helperClient.restoreNormalSleep { [weak self] result in
      self?.completeAction(result, failureTitle: "Liddddd Couldn’t Turn Sleep Back On",
                           fallback: "The helper could not turn sleep back on.")
    }
  }

  private func completeAction(
    _ result: Result<HelperReply, Error>,
    failureTitle: String,
    fallback: String
  ) {
    switch result {
    case .success(let reply):
      apply(reply)
      if reply.success {
        finishOperation()
      } else {
        finishWithAlert(failureTitle, message: reply.message ?? fallback, refresh: false)
      }
    case .failure(let error):
      let identified = applyConnectionIssue(error)
      finishWithAlert(failureTitle, message: error.localizedDescription, refresh: !identified)
    }
  }

  private enum HelperChange {
    case repair
    case update
    case remove
  }

  @objc func repairHelper() {
    guard beginOperation() else { return }
    confirmHelperChange(.repair)
  }

  @objc func updateHelper() {
    guard beginOperation() else { return }
    confirmHelperChange(.update)
  }

  @objc func removeHelper() {
    guard beginOperation() else { return }
    afterMenuCloses { [weak self] in
      guard let self else { return }
      if AppAlerts.confirmRemoval() {
        self.confirmHelperChange(.remove)
      } else {
        self.finishOperation()
      }
    }
  }

  private func confirmHelperChange(_ change: HelperChange, checkedReachability: Bool = false) {
    guard !AppDelegate.isSystemQuitting else {
      finishOperation()
      return
    }
    guard helperInstaller.isEnabled else {
      performHelperChange(change, wasUnreachable: true)
      return
    }
    let completion: HelperClient.Completion<HelperAcknowledgement> = { [weak self] result in
      guard let self else { return }
      switch result {
      case .success(let reply) where reply.success:
        self.performHelperChange(change, wasUnreachable: false)
      case .failure(let error) where (error as? HelperClientError) == .timedOut:
        self.reportHelperBusy()
      case .failure(let error)
        where change != .update && (error as? HelperClientError) == .signatureRejected:
        self.performHelperChange(change, wasUnreachable: true)
      case .failure(let error)
        where change != .update && !checkedReachability
          && (error as? HelperClientError) == .connectionFailed:
        self.checkReachability(for: change)
      default:
        let removing = change == .remove
        let title = removing ? "The Helper Couldn’t Be Removed" : AppAlerts.stopFailureTitle
        let fallback = removing ? "The helper refused to prepare for removal." : Self.stopFailure
        self.finishWithAlert(title, message: self.failureMessage(result, fallback: fallback) ?? fallback)
      }
    }
    if change == .remove {
      helperClient.prepareForRemoval(completion: completion)
    } else {
      helperClient.confirmStop(completion: completion)
    }
  }

  private func checkReachability(for change: HelperChange) {
    guard !AppDelegate.isSystemQuitting else {
      finishOperation()
      return
    }
    helperClient.status { [weak self] result in
      guard let self else { return }
      let statusError: Error?
      switch result {
      case .success: statusError = nil
      case .failure(let error): statusError = error
      }
      switch HelperReachability(isEnabled: self.helperInstaller.isEnabled, statusError: statusError) {
      case .unreachable: self.performHelperChange(change, wasUnreachable: true)
      case .busy: self.reportHelperBusy()
      case .reachable: self.confirmHelperChange(change, checkedReachability: true)
      }
    }
  }

  private func performHelperChange(_ change: HelperChange, wasUnreachable: Bool) {
    guard !AppDelegate.isSystemQuitting else {
      finishOperation()
      return
    }

    // Keep registration separate from reachability. Approval can be pending
    // for an item that still needs to be unregistered.
    let wasRegistered = helperInstaller.isRegistered
    Task { @MainActor in
      guard !AppDelegate.isSystemQuitting else {
        finishOperation()
        return
      }
      do {
        if change == .remove {
          if wasRegistered { try await helperInstaller.uninstallHelper() }
          reportSuccessfulRemoval(wasUnreachable: wasUnreachable)
        } else {
          try await helperInstaller.repairHelper(replacingRegisteredHelper: wasRegistered)
          resetAfterHelperReplacement()
          finishOperation()
          refreshAvailability()
        }
      } catch {
        let title: String
        switch change {
        case .repair: title = "The Helper Couldn’t Be Repaired"
        case .update: title = "The Helper Couldn’t Be Updated"
        case .remove: title = "The Helper Couldn’t Be Removed"
        }
        var message = error.localizedDescription
        if change != .remove, case .unavailable = helperInstaller.currentAvailability() {
          message += "\n\nOpen the menu and choose Try Again."
        }
        finishWithAlert(title, message: message)
      }
    }
  }

  private func reportHelperBusy() {
    finishWithAlert("The Helper Is Busy", message: "Try again in a moment.")
  }

  private func reportSuccessfulRemoval(wasUnreachable: Bool) {
    if wasUnreachable {
      showAlert(
        "Helper Removed",
        message: "If your Mac won’t sleep, run this in Terminal: sudo pmset -a disablesleep 0"
      ) { [weak self] in self?.finishRemoval() }
    } else {
      finishRemoval()
    }
  }

  private func finishWithAlert(_ title: String, message: String, refresh: Bool = true) {
    showAlert(title, message: message) { [weak self] in
      self?.finishOperation()
      if refresh { self?.refreshAvailability() }
    }
  }

  private func showAlert(
    _ title: String, message: String, then: @escaping @MainActor @Sendable () -> Void
  ) {
    afterMenuCloses {
      AppAlerts.show(title, message: message)
      then()
    }
  }

  func failureMessage(
    _ result: Result<HelperAcknowledgement, Error>,
    fallback: String
  ) -> String? {
    switch result {
    case .success(let reply): reply.success ? nil : (reply.message ?? fallback)
    case .failure(let error): error.localizedDescription
    }
  }

  @objc func openApprovalSettings() {
    helperInstaller.openApprovalSettings()
  }

  @objc func openRepository() {
    NSWorkspace.shared.open(LidddddConstants.repositoryURL)
  }
}

@MainActor
enum AppAlerts {
  static let stopFailureTitle = "Liddddd Couldn’t Stop"
  private static var activeAlert: NSAlert?

  static func show(_ title: String, message: String) {
    let alert = make(title, message: message)
    alert.addButton(withTitle: "OK")
    _ = run(alert)
  }

  static func confirmRemoval() -> Bool {
    confirm(
      "Remove the Liddddd Helper?",
      message: "Liddddd will stop and your Mac will sleep normally again. After that, you can move Liddddd to the Trash.",
      action: "Remove"
    )
  }

  static func confirmQuitAfterStopFailure(_ message: String) -> Bool {
    confirm(
      stopFailureTitle,
      message: "Your Mac may stay awake with the lid closed. \(message)",
      action: "Quit Anyway"
    )
  }

  private static func confirm(_ title: String, message: String, action: String) -> Bool {
    let alert = make(title, message: message)
    let button = alert.addButton(withTitle: action)
    button.hasDestructiveAction = true
    let cancel = alert.addButton(withTitle: "Cancel")
    button.keyEquivalent = ""
    cancel.keyEquivalent = "\r"
    alert.window.defaultButtonCell = cancel.cell as? NSButtonCell
    return run(alert) == .alertFirstButtonReturn
  }

  static func dismissForSystemQuit() {
    if let activeAlert, NSApp.modalWindow === activeAlert.window {
      NSApp.stopModal(withCode: .abort)
    }
  }

  private static func run(_ alert: NSAlert) -> NSApplication.ModalResponse {
    guard !AppDelegate.isSystemQuitting else { return .abort }
    NSApp.activate()
    guard !AppDelegate.isSystemQuitting else { return .abort }
    activeAlert = alert
    defer { activeAlert = nil }
    return alert.runModal()
  }

  private static func make(_ title: String, message: String) -> NSAlert {
    let alert = NSAlert()
    alert.alertStyle = .warning
    alert.messageText = title
    alert.informativeText = message
    return alert
  }
}
