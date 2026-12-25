import AppKit
import CoreServices

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
  static let aboutTitle = "About Liddddd"
  private(set) static var isSystemQuitting = false
  private var menuController: MenuController?
  private var waitingForTerminationReply = false

  func applicationDidFinishLaunching(_ notification: Notification) {
    NSApp.setActivationPolicy(.regular)
    buildMainMenu()
    NSWorkspace.shared.notificationCenter.addObserver(
      self, selector: #selector(willPowerOff(_:)),
      name: NSWorkspace.willPowerOffNotification, object: nil
    )

    let menuController = MenuController(helperClient: HelperClient(), helperInstaller: HelperInstaller())
    self.menuController = menuController

    // Wait for AppKit to place the status item before using it as the menu anchor.
    let opener = Timer(timeInterval: 0.25, repeats: false) { _ in
      MainActor.assumeIsolated { menuController.showMenu() }
    }
    RunLoop.main.add(opener, forMode: .common)
  }

  func applicationDidBecomeActive(_ notification: Notification) {
    menuController?.refreshAvailability()
  }

  func applicationShouldHandleReopen(
    _ sender: NSApplication,
    hasVisibleWindows flag: Bool
  ) -> Bool {
    onNextRunLoopPass { [weak self] in
      self?.menuController?.showMenu()
    }
    return true
  }

  func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
    if isSystemQuitEvent { markSystemQuit() }
    if Self.isSystemQuitting {
      waitingForTerminationReply = false
      return .terminateNow
    }
    guard !waitingForTerminationReply else { return .terminateLater }
    guard let menuController, menuController.shouldWaitForTermination else { return .terminateNow }

    waitingForTerminationReply = true
    onNextRunLoopPass { [weak self] in
      guard self?.waitingForTerminationReply == true, !Self.isSystemQuitting else { return }
      menuController.stopForTermination { [weak self] message in
        guard self?.waitingForTerminationReply == true, !Self.isSystemQuitting else { return }
        let shouldQuit = message.map { AppAlerts.confirmQuitAfterStopFailure($0) } ?? true
        self?.finishTermination(shouldQuit: shouldQuit, sender: sender)
      }
    }
    return .terminateLater
  }

  // The menu runs its own event loop inside whatever opened it, and a quit
  // then waits inside the menu's action. The main dispatch queue cannot run
  // from inside one of its own blocks, so work queued there from an open menu
  // would never start. Run loop blocks do not have that limit.
  private func onNextRunLoopPass(_ action: @escaping @MainActor @Sendable () -> Void) {
    let runLoop = CFRunLoopGetMain()
    CFRunLoopPerformBlock(runLoop, CFRunLoopMode.commonModes.rawValue) {
      MainActor.assumeIsolated { action() }
    }
    CFRunLoopWakeUp(runLoop)
  }

  @objc private func willPowerOff(_ notification: Notification) {
    markSystemQuit()
    finishTermination(shouldQuit: true, sender: NSApp)
  }

  private func markSystemQuit() {
    Self.isSystemQuitting = true
    AppAlerts.dismissForSystemQuit()
  }

  private func finishTermination(shouldQuit: Bool, sender: NSApplication) {
    guard waitingForTerminationReply else { return }
    waitingForTerminationReply = false
    sender.reply(toApplicationShouldTerminate: shouldQuit)
  }

  @objc func showAbout() {
    NSApp.activate()
    NSApp.orderFrontStandardAboutPanel(
      options: [
        .credits: NSAttributedString(string: "Keeps your Mac awake with the lid closed."),
        // An empty build number leaves just "Version 1.1.0".
        .version: "",
      ])
  }

  @objc func quit() {
    NSApp.terminate(nil)
  }

  private func buildMainMenu() {
    let menu = NSMenu()
    let appItem = NSMenuItem()
    let appMenu = NSMenu(title: "Liddddd")
    appMenu.addItem(withTitle: Self.aboutTitle, action: #selector(showAbout), keyEquivalent: "").target = self
    appMenu.addItem(.separator())
    appMenu.addItem(withTitle: "Quit Liddddd", action: #selector(quit), keyEquivalent: "q").target = self
    appItem.submenu = appMenu
    menu.addItem(appItem)
    NSApp.mainMenu = menu
  }

  private var isSystemQuitEvent: Bool {
    guard let event = NSAppleEventManager.shared().currentAppleEvent,
      event.eventID == kAEQuitApplication,
      let reason = event.attributeDescriptor(forKeyword: kAEQuitReason)?.typeCodeValue
    else { return false }

    switch reason {
    case kAEQuitAll, kAELogOut, kAEReallyLogOut, kAEShowRestartDialog, kAERestart,
      kAEShowShutdownDialog, kAEShutDown:
      return true
    default: return false
    }
  }
}
