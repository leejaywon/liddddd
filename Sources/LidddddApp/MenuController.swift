import AppKit
import LidddddCore

enum MenuState: Equatable {
  case wrongLocation
  case approvalRequired
  case unavailable(String)
  case signatureRejected
  case repairRequired
  case updateRequired
  case external
  case unknown
  case loading
  case noBattery
  case off
  case on

  var iconState: MenuBarIconState {
    switch self {
    case .on: .on
    case .off, .loading, .noBattery: .off
    default: .attention
    }
  }
}

@MainActor
final class MenuController: NSObject, NSMenuDelegate {
  private let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
  private lazy var items = MenuItems(target: self)
  let helperClient: HelperClient
  let helperInstaller: HelperInstaller
  private(set) var state: MenuState = .loading
  private var operationInFlight = false
  private var status: HelperStatus?
  private var helperIsEnabled = false
  private var statusError: String?
  /// Why the last Start or Stop failed. Status polls leave it alone.
  var startStopError: String?
  private var statusFailures = 0
  private var statusRetry: Timer?
  private var pendingStatus: UUID?
  private var newestSequence: UInt64 = 0
  private var pendingQuit: (@MainActor @Sendable (String?) -> Void)?

  private var isMenuOpen = false {
    didSet { items.isMenuOpen = isMenuOpen }
  }
  private var openTimer: Timer?
  private var nextOpenPoll: TimeInterval = 0
  private var closedPoll: Timer?
  private var expiryPoll: Timer?
  private var didPollAfterExpiry = false
  private var endUptime: TimeInterval?
  private var iconState: MenuBarIconState?

  init(helperClient: HelperClient, helperInstaller: HelperInstaller) {
    self.helperClient = helperClient
    self.helperInstaller = helperInstaller
    super.init()

    items.menu.delegate = self
    statusItem.menu = items.menu
    statusItem.isVisible = true
    statusItem.button?.imagePosition = .imageOnly
    statusItem.button?.imageScaling = .scaleProportionallyDown
    NSWorkspace.shared.notificationCenter.addObserver(
      self, selector: #selector(didWake(_:)), name: NSWorkspace.didWakeNotification, object: nil
    )

    applyAvailability(helperInstaller.ensureRegistered())
    refreshStatus()
  }

  func menuWillOpen(_ menu: NSMenu) {
    isMenuOpen = true
    updateClosedTimers()
    render()
    nextOpenPoll = uptime + 5
    openTimer = timer(after: 1, repeats: true) { controller in
      controller.renderTime()
      if controller.uptime >= controller.nextOpenPoll {
        controller.nextOpenPoll = controller.uptime + 5
        controller.refreshAvailability()
      }
    }
    refreshAvailability()
  }

  func menuDidClose(_ menu: NSMenu) {
    isMenuOpen = false
    startStopError = nil
    openTimer?.invalidate()
    openTimer = nil
    updateClosedTimers()
  }

  func showMenu() {
    guard !isMenuOpen, !AppDelegate.isSystemQuitting else { return }
    statusItem.button?.performClick(nil)
  }

  @objc private func didWake(_ notification: Notification) {
    refreshAvailability()
  }

  @objc func retrySetup() {
    guard beginOperation() else { return }
    applyAvailability(helperInstaller.ensureRegistered())
    finishOperation()
    refreshStatus()
  }

  @objc func refreshAvailability() {
    guard !operationInFlight, !AppDelegate.isSystemQuitting else { return }
    applyAvailability(helperInstaller.currentAvailability())
    refreshStatus()
  }

  private func applyAvailability(_ availability: HelperAvailability) {
    let previous = helperIsEnabled
    if case .ready = availability {
      helperIsEnabled = true
      if !previous { setState(.loading) }
    } else {
      helperIsEnabled = false
      pendingStatus = nil
      statusFailures = 0
      statusRetry?.invalidate()
      statusRetry = nil
      switch availability {
      case .ready: break
      case .wrongLocation: setState(.wrongLocation)
      case .approvalRequired: setState(.approvalRequired)
      case .repairRequired: setState(.repairRequired)
      case .unavailable(let reason): setState(.unavailable(reason))
      }
    }
    render()
    updateClosedTimers()
  }

  func refreshStatus() {
    guard helperIsEnabled, !operationInFlight, pendingStatus == nil,
      !AppDelegate.isSystemQuitting
    else { return }
    statusRetry?.invalidate()
    statusRetry = nil
    let request = UUID()
    pendingStatus = request
    helperClient.status { [weak self] result in
      guard let self, self.pendingStatus == request else { return }
      self.pendingStatus = nil

      switch result {
      case .success(let reply):
        self.statusFailures = 0
        self.apply(reply, isStatusRequest: true)
      case .failure(let error):
        self.handleStatusFailure(error)
      }
    }
  }

  private func handleStatusFailure(_ error: Error) {
    if (error as? HelperClientError) == .timedOut {
      statusFailures = 0
      retryStatus()
      return
    } else if applyConnectionIssue(error) {
      statusFailures = 0
    } else {
      statusFailures += 1
      if statusFailures == 1 {
        // Keep the last menu on a transient failure and retry even when closed and off.
        retryStatus()
        return
      }
      setState(.repairRequired)
    }
    render()
    updateClosedTimers()
  }

  private func retryStatus() {
    statusRetry = timer(after: 1, repeats: false) { $0.refreshAvailability() }
  }

  func applyConnectionIssue(_ error: Error) -> Bool {
    if (error as? HelperClientError) == .signatureRejected {
      setState(.signatureRejected)
    } else if error is HelperReplyError {
      setState(.updateRequired)
    } else {
      return false
    }
    return true
  }

  func apply(_ reply: HelperReply, isStatusRequest: Bool = false) {
    if let sequence = reply.requestSequence {
      guard sequence >= newestSequence else { return }
      newestSequence = sequence
    }
    guard reply.protocolVersion == LidddddConstants.protocolVersion,
      reply.helperVersion == LidddddConstants.helperVersion
    else {
      setState(.updateRequired)
      render()
      return
    }

    status = reply.status
    if reply.status.isActive, let remaining = reply.status.remainingSeconds {
      if remaining > 0 || endUptime == nil { endUptime = uptime + remaining }
      if remaining > 2 { didPollAfterExpiry = false }
    } else {
      endUptime = nil
      didPollAfterExpiry = false
    }

    switch reply.status.ownership {
    case .external: setState(.external)
    case .unknown: setState(.unknown)
    case .normal, .managed:
      setState(reply.status.isActive ? .on : (reply.status.hasInternalBattery ? .off : .noBattery))
    }
    if isStatusRequest {
      statusError = reply.success ? nil : reply.message
    }
    render()
    updateClosedTimers()
  }

  func resetAfterHelperReplacement() {
    status = nil
    endUptime = nil
    didPollAfterExpiry = false
    statusFailures = 0
    helperIsEnabled = false
    setState(.loading)
    applyAvailability(helperInstaller.currentAvailability())
  }

  private func setState(_ newState: MenuState) {
    if state != newState {
      state = newState
      statusError = nil
    }
  }

  func beginOperation() -> Bool {
    guard !operationInFlight, !AppDelegate.isSystemQuitting else { return false }
    operationInFlight = true
    startStopError = nil
    // Discard even failed reads from before a mutation. Their result may
    // arrive after the operation reports the new helper state.
    pendingStatus = nil
    statusFailures = 0
    statusRetry?.invalidate()
    statusRetry = nil
    render()
    updateClosedTimers()
    return true
  }

  func finishOperation() {
    operationInFlight = false
    render()
    updateClosedTimers()
    if let pendingQuit {
      self.pendingQuit = nil
      stopForTermination(completion: pendingQuit)
    }
  }

  func finishRemoval() {
    let alreadyQuitting = pendingQuit != nil
    finishOperation()
    if !alreadyQuitting { NSApp.terminate(nil) }
  }

  var shouldWaitForTermination: Bool {
    helperInstaller.isEnabled
  }

  func stopForTermination(completion: @escaping @MainActor @Sendable (String?) -> Void) {
    guard helperInstaller.isEnabled, !AppDelegate.isSystemQuitting else {
      completion(nil)
      return
    }
    if operationInFlight {
      pendingQuit = completion
      return
    }
    guard beginOperation() else {
      completion(nil)
      return
    }
    helperClient.confirmStop { [weak self] result in
      guard let self else { return }
      let message = self.failureMessage(result, fallback: Self.stopFailure)
      if message == nil {
        completion(nil)
        self.finishOperation()
      } else {
        self.afterMenuCloses {
          completion(message)
          self.finishOperation()
          self.refreshAvailability()
        }
      }
    }
  }

  private func render() {
    items.render(
      state: state, status: status, statusError: startStopError ?? statusError,
      operationInFlight: operationInFlight, isHelperRegistered: helperInstaller.isRegistered,
      countdown: countdown
    )
    if iconState != state.iconState {
      iconState = state.iconState
      statusItem.button?.image = MenuBarIcon.image(for: state.iconState)
      statusItem.button?.toolTip = state.iconState.tooltip
    }
  }

  private func renderTime() {
    items.renderTime(countdown)
  }

  private var countdown: String? {
    guard state == .on, let endUptime else { return nil }
    return MenuText.countdown(remainingSeconds: endUptime - uptime, now: Date())
  }

  func afterMenuCloses(_ action: @escaping @MainActor @Sendable () -> Void) {
    if isMenuOpen { items.menu.cancelTrackingWithoutAnimation() }
    // A quit waits in the modal panel mode, where an alert must still appear.
    RunLoop.main.perform(inModes: [.default, .modalPanel]) {
      MainActor.assumeIsolated { action() }
    }
  }

  @objc func selectDuration(_ item: NSMenuItem) {
    AppPreferences.duration = TimeInterval(item.tag * 60)
    items.renderPreferences()
    closeSubmenu(containing: item)
  }

  @objc func selectBatteryFloor(_ item: NSMenuItem) {
    AppPreferences.batteryFloor = item.tag
    items.renderPreferences()
    closeSubmenu(containing: item)
  }

  /// Presses the left arrow for the user. It closes only the open submenu,
  /// while `cancelTracking` on a submenu closes its parent too.
  private func closeSubmenu(containing item: NSMenuItem) {
    let leftArrow = String(UnicodeScalar(NSLeftArrowFunctionKey)!)
    guard let window = item.view?.window,
      let event = NSEvent.keyEvent(
        with: .keyDown, location: .zero, modifierFlags: [.numericPad, .function],
        timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: window.windowNumber,
        context: nil, characters: leftArrow, charactersIgnoringModifiers: leftArrow,
        isARepeat: false, keyCode: 123)
    else { return }
    NSApp.postEvent(event, atStart: false)
  }

  private var uptime: TimeInterval { BootClock.seconds }

  private func updateClosedTimers() {
    guard !isMenuOpen, !operationInFlight, helperIsEnabled, status?.isActive == true else {
      closedPoll?.invalidate()
      closedPoll = nil
      expiryPoll?.invalidate()
      expiryPoll = nil
      return
    }

    if closedPoll == nil {
      closedPoll = timer(after: 60, repeats: true) { $0.refreshAvailability() }
    }
    expiryPoll?.invalidate()
    expiryPoll = nil
    if let endUptime, !didPollAfterExpiry {
      expiryPoll = timer(after: max(0.01, endUptime + 2 - uptime), repeats: false) { controller in
        controller.expiryPoll = nil
        controller.didPollAfterExpiry = true
        controller.refreshAvailability()
      }
    }
  }

  private func timer(
    after interval: TimeInterval,
    repeats: Bool,
    action: @escaping @MainActor @Sendable (MenuController) -> Void
  ) -> Timer {
    let timer = Timer(timeInterval: interval, repeats: repeats) { [weak self] _ in
      MainActor.assumeIsolated {
        if let self { action(self) }
      }
    }
    RunLoop.main.add(timer, forMode: .common)
    return timer
  }
}
