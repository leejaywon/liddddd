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
  private let startStop = NSMenuItem()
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
  // A separate item, because an open menu truncates a title that grows.
  private let quitAndStop = NSMenuItem(
    title: "Quit and Stop", action: #selector(AppDelegate.quit), keyEquivalent: "")
  private var isOn = false
  var isMenuOpen = false {
    didSet { fitMenu() }
  }
  private let choicesWidth = MenuRowMetrics.submenuWidth(
    for: AppPreferences.durationChoices.map { MenuItems.durationTitle($0.title) }
      + AppPreferences.batteryFloorChoices.map { MenuItems.batteryFloorTitle($0) })

  init(target: MenuController) {
    menu.autoenablesItems = false
    action.target = target
    startStop.target = target
    let iconColumn = MenuRowMetrics.native.iconColumn(for: [
      "play.fill", "stop.fill", "clock", "battery.0percent", "battery.25percent",
      "battery.50percent", "battery.75percent", "battery.100percent", "thermometer.medium",
    ])
    for item in [startStop, time, battery, temperature] {
      item.view = MenuRowView(item: item, iconColumn: iconColumn)
    }
    for item in [
      header, detail, secondaryDetail, actionSeparator, action, startStop, controlsSeparator, time,
      battery, temperature, duration, batteryFloor, lastStopSeparator, lastStop, statusError,
      .separator(), more, quit, quitAndStop,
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
    quitAndStop.target = NSApp.delegate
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
      item.view = MenuRowView(item: item)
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
      item.view = MenuRowView(item: item)
    }
    batteryFloor.submenu = batteryFloorMenu
    time.isEnabled = false
    updateRow(of: time, symbol: "clock")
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
    case .off, .on:
      renderState()
    }

    action.isEnabled = !operationInFlight
    startStop.isHidden = state != .off && state != .on
    renderStartStop(isEnabled: !operationInFlight)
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
    quitAndStop.isHidden = status?.isActive != true
    quit.isHidden = !quitAndStop.isHidden
    fitMenu()
  }

  func renderTime(_ title: String?) {
    let title = isOn ? title : nil
    time.isHidden = title == nil
    if let title, time.title != title {
      time.title = title
      updateRow(of: time)
      fitMenu()
    }
  }

  func renderPreferences() {
    let selection = AppPreferences.duration
    for item in duration.submenu?.items ?? [] {
      let selected = TimeInterval(item.tag * 60) == selection
      item.state = selected ? .on : .off
      if selected { duration.title = Self.durationTitle(item.title) }
      updateRow(of: item)
    }
    let floor = AppPreferences.batteryFloor
    batteryFloor.title = Self.batteryFloorTitle(floor)
    for item in batteryFloor.submenu?.items ?? [] {
      item.state = item.tag == floor ? .on : .off
      updateRow(of: item)
    }
  }

  private static func durationTitle(_ choice: String) -> String { "Stop after: \(choice)" }

  private static func batteryFloorTitle(_ percent: Int) -> String { "Stop at battery: \(percent)%" }

  private func renderStartStop(isEnabled: Bool) {
    startStop.title = isOn ? "Stop" : "Start"
    startStop.action = isOn ? #selector(MenuController.stop) : #selector(MenuController.start)
    startStop.isEnabled = isEnabled
    updateRow(of: startStop, symbol: isOn ? "stop.fill" : "play.fill")
  }

  private func updateRow(of item: NSMenuItem, symbol: String? = nil) {
    guard let row = item.view as? MenuRowView else { return }
    if let symbol { row.symbolName = symbol }
    row.update()
  }

  // A menu widens for a custom row but never narrows again, even after the row
  // is hidden. Its minimum width can do both, but only while the menu is open:
  // the menu cannot get narrower than the minimum width it was opened with.
  private func fitMenu() {
    guard isMenuOpen else {
      menu.minimumWidth = 0
      return
    }
    var widths = [startStop, time, battery, temperature]
      .filter { !$0.isHidden }
      .compactMap { ($0.view as? MenuRowView)?.naturalWidth }
    // Fit every choice, so that picking one does not resize the menu.
    if !duration.isHidden { widths.append(choicesWidth) }
    menu.minimumWidth = widths.max() ?? 0
  }

  private func renderState(
    _ heading: String? = nil,
    _ primary: String? = nil,
    _ secondary: String? = nil,
    action command: (title: String, selector: Selector)? = nil
  ) {
    row(header, heading)
    row(detail, primary)
    row(secondaryDetail, secondary)
    actionSeparator.isHidden = command == nil || heading == nil
    action.isHidden = command == nil
    action.action = command?.selector
    action.title = command?.title ?? ""
  }

  private func renderReadings(_ status: HelperStatus?) {
    if let percent = status?.batteryPercent, let floor = status?.batteryFloor {
      row(battery, "\(percent)% · stops at \(floor)%")
      battery.setAccessibilityLabel("Battery: \(percent)%. Stops at \(floor)%.")
      updateRow(of: battery, symbol: batterySymbol(for: percent))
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
    updateRow(of: temperature, symbol: "thermometer.medium")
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
