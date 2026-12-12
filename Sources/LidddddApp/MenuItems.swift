import AppKit
import LidddddCore

@MainActor
final class MenuItems {
  let menu = NSMenu()

  private let header = NSMenuItem()
  private let detail = NSMenuItem()
  private let secondaryDetail = NSMenuItem()
  private let actionSeparator = NSMenuItem.separator()
  private let action = NSMenuItem()
  private let controlsSeparator = NSMenuItem.separator()
  private let time = NSMenuItem()
  private let battery = NSMenuItem()
  private let temperature = NSMenuItem()
  private let duration = NSMenuItem()
  private let batteryFloor = NSMenuItem()
  private let lastStopSeparator = NSMenuItem.separator()
  private let lastStop = NSMenuItem()
  private let statusError = NSMenuItem()
  private let more = NSMenuItem(title: "More", action: nil, keyEquivalent: "")
  private let removeSeparator = NSMenuItem.separator()
  private let remove = NSMenuItem(
    title: "Remove Helper", action: #selector(MenuController.removeHelper), keyEquivalent: "")
  private let quit = NSMenuItem(
    title: "Quit", action: #selector(AppDelegate.quit), keyEquivalent: "")
  private var isOn = false

  init(target: MenuController) {
    menu.autoenablesItems = false
    action.target = target
    for item in [
      header, detail, secondaryDetail, actionSeparator, action, controlsSeparator, time, battery,
      temperature, duration, batteryFloor, lastStopSeparator, lastStop, statusError,
      .separator(), more, quit,
    ] {
      menu.addItem(item)
    }

    let moreMenu = NSMenu(title: more.title)
    moreMenu.autoenablesItems = false
    moreMenu.minimumWidth = 190
    let about = moreMenu.addItem(
      withTitle: AppDelegate.aboutTitle, action: #selector(AppDelegate.showAbout), keyEquivalent: "")
    about.target = NSApp.delegate
    quit.target = NSApp.delegate
    let repository = moreMenu.addItem(
      withTitle: "View on GitHub", action: #selector(MenuController.openRepository), keyEquivalent: "")
    repository.target = target
    remove.target = target
    moreMenu.addItem(removeSeparator)
    moreMenu.addItem(remove)
    more.submenu = moreMenu

    let durationMenu = NSMenu()
    durationMenu.autoenablesItems = false
    for (minutes, title) in AppPreferences.durationChoices {
      let item = durationMenu.addItem(
        withTitle: title, action: #selector(MenuController.selectDuration(_:)), keyEquivalent: "")
      item.target = target
      item.tag = minutes
    }
    duration.submenu = durationMenu

    let batteryFloorMenu = NSMenu()
    batteryFloorMenu.autoenablesItems = false
    for percent in AppPreferences.batteryFloorChoices {
      let item = batteryFloorMenu.addItem(
        withTitle: "\(percent)%", action: #selector(MenuController.selectBatteryFloor(_:)),
        keyEquivalent: "")
      item.target = target
      item.tag = percent
    }
    batteryFloor.submenu = batteryFloorMenu
    time.image = symbol("clock")
    time.isEnabled = false
    renderPreferences()
  }

  func render(
    state: MenuState,
    status: HelperStatus?,
    statusError message: String?,
    operationInFlight: Bool,
    isHelperRegistered: Bool,
    countdown: String?
  ) {
    isOn = state == .on
    switch state {
    case .wrongLocation:
      renderState("Move Liddddd to Applications",
                  "Drag it to the Applications folder, then open it there.")
    case .approvalRequired:
      renderState("Allow Liddddd in System Settings",
                  "Turn on Liddddd under Login Items & Extensions.",
                  action: ("Open System Settings", #selector(MenuController.openApprovalSettings)))
    case .unavailable(let reason):
      renderState("Liddddd Can’t Start", reason,
                  action: ("Try Again", #selector(MenuController.retrySetup)))
    case .signatureRejected:
      renderState("Liddddd Can’t Start", HelperClientError.signatureRejected.localizedDescription)
    case .repairRequired:
      renderState("Liddddd Needs Repair", "Its helper is missing or not running.",
                  action: ("Repair", #selector(MenuController.repairHelper)))
    case .updateRequired:
      renderState("Liddddd Needs an Update", "Its helper is from a different version.",
                  "If Liddddd is on, it stops first.",
                  action: ("Update Helper", #selector(MenuController.updateHelper)))
    case .external:
      renderState("Mac Sleep Is Already Off", "Another app or command turned it off.",
                  "Liddddd isn’t managing it, so nothing will turn it back on.",
                  action: ("Turn Sleep Back On", #selector(MenuController.restoreNormalSleep)))
    case .unknown:
      renderState("Liddddd Can’t Check Mac Sleep", "Try again in a moment.",
                  action: ("Check Again", #selector(MenuController.refreshAvailability)))
    case .loading:
      renderState(nil, "Loading…")
    case .noBattery:
      renderState("Liddddd Needs a MacBook", "This Mac has no battery.")
    case .off:
      renderState(action: ("Start", #selector(MenuController.start)), image: "play.fill")
    case .on:
      renderState(action: ("Stop", #selector(MenuController.stop)), image: "stop.fill")
    }

    action.isEnabled = !operationInFlight
    controlsSeparator.isHidden = state != .off && state != .on
    duration.isHidden = state != .off
    batteryFloor.isHidden = state != .off
    renderReadings(isOn ? status : nil)
    renderTime(countdown)

    let stopReason = state == .off
      ? MenuText.stopReason(status?.lastStopReason, batteryFloor: status?.lastStopBatteryFloor)
      : nil
    row(lastStop, stopReason)
    lastStopSeparator.isHidden = stopReason == nil

    let visibleRows = [header, detail, secondaryDetail, time, battery, temperature, lastStop]
    let duplicatesRow = visibleRows.contains { !$0.isHidden && $0.title == message }
    row(statusError, duplicatesRow ? nil : message, warning: true)

    remove.isHidden = !isHelperRegistered
    removeSeparator.isHidden = remove.isHidden
    remove.isEnabled = !operationInFlight
    quit.title = status?.isActive == true ? "Quit and Stop" : "Quit"
  }

  func renderTime(_ title: String?) {
    let title = isOn ? title : nil
    time.isHidden = title == nil
    if let title, time.title != title { time.title = title }
  }

  func renderPreferences() {
    let selection = AppPreferences.duration
    for item in duration.submenu?.items ?? [] {
      let selected = TimeInterval(item.tag * 60) == selection
      item.state = selected ? .on : .off
      if selected { duration.title = "Stop after: \(item.title)" }
    }
    let floor = AppPreferences.batteryFloor
    batteryFloor.title = "Stop at battery: \(floor)%"
    for item in batteryFloor.submenu?.items ?? [] {
      item.state = item.tag == floor ? .on : .off
    }
  }

  private func renderState(
    _ heading: String? = nil,
    _ primary: String? = nil,
    _ secondary: String? = nil,
    action command: (title: String, selector: Selector)? = nil,
    image: String? = nil
  ) {
    row(header, heading)
    row(detail, primary)
    row(secondaryDetail, secondary)
    actionSeparator.isHidden = command == nil || heading == nil
    action.isHidden = command == nil
    action.action = command?.selector
    action.title = command?.title ?? ""
    action.image = image.flatMap { symbol($0) }
  }

  private func renderReadings(_ status: HelperStatus?) {
    if let percent = status?.batteryPercent, let floor = status?.batteryFloor {
      row(battery, "\(percent)% · stops at \(floor)%")
      battery.image = symbol(batterySymbol(for: percent))
      battery.setAccessibilityLabel("Battery: \(percent)%. Stops at \(floor)%.")
    } else {
      row(battery, nil)
    }

    let cutoff = LidddddConstants.temperatureCutoffCelsius
    if let reading = status?.temperatureCelsius {
      let text = String(format: "%.0f°C", reading)
      let limit = String(format: "%.0f°C", cutoff)
      row(temperature, "\(text) · stops at \(limit)", warning: reading >= cutoff - 5)
      temperature.setAccessibilityLabel("Temperature: \(text). Stops at \(limit).")
    } else {
      row(temperature, status == nil ? nil : "Stops if your Mac gets too hot.")
      temperature.setAccessibilityLabel("Temperature unavailable. Stops if your Mac gets too hot.")
    }
    temperature.image = symbol("thermometer.medium")
  }

  private func row(_ item: NSMenuItem, _ title: String?, warning: Bool = false) {
    item.isHidden = title == nil
    item.isEnabled = false
    guard let title else { return }
    item.attributedTitle = nil
    item.title = title
    if warning {
      item.attributedTitle = NSAttributedString(
        string: title, attributes: [.foregroundColor: NSColor.systemOrange])
    }
  }

  private func symbol(_ name: String) -> NSImage? {
    let image = NSImage(systemSymbolName: name, accessibilityDescription: nil)
    image?.isTemplate = true
    return image
  }

  private func batterySymbol(for percent: Int) -> String {
    switch percent {
    case ..<13: "battery.0percent"
    case ..<38: "battery.25percent"
    case ..<63: "battery.50percent"
    case ..<88: "battery.75percent"
    default: "battery.100percent"
    }
  }
}
