import AppKit

/// Draws a menu item like a native row, but leaves the menu open when chosen.
/// The item still supplies the title, state, target, and action. The row holds
/// its own symbol, because an item with an image makes the menu indent the
/// native items around it.
@MainActor
final class MenuRowView: NSView {
  private weak var item: NSMenuItem?
  private let metrics = MenuRowMetrics.native
  private let selection = NSVisualEffectView()
  private let icon = NSImageView()
  private let label = NSTextField(labelWithString: "")
  private let iconColumn: CGFloat?
  private let textStart: CGFloat
  private var iconWidth: CGFloat = 0
  private var isHovered = false

  var symbolName: String? {
    didSet {
      guard symbolName != oldValue else { return }
      icon.image = symbolName.flatMap(MenuRowMetrics.symbol)
      iconWidth = icon.image.map(metrics.imageWidth) ?? 0
      needsLayout = true
    }
  }

  /// The width a native row would need for this title.
  var naturalWidth: CGFloat {
    textStart + MenuRowMetrics.textWidth(label.stringValue) + metrics.inset
  }

  /// Shows symbols centered in a column of this width, or a checkmark without one.
  init(item: NSMenuItem, iconColumn: CGFloat? = nil) {
    self.item = item
    self.iconColumn = iconColumn
    let leading = iconColumn.map { [metrics] in $0 + metrics.imageGap } ?? metrics.stateAdvance
    textStart = metrics.inset + leading
    super.init(frame: .zero)

    selection.material = .selection
    selection.blendingMode = .behindWindow
    selection.state = .active
    selection.isEmphasized = true
    selection.isHidden = true
    selection.wantsLayer = true
    selection.layer?.cornerRadius = metrics.selectionRadius
    selection.layer?.cornerCurve = .continuous
    selection.layer?.masksToBounds = true
    icon.imageScaling = .scaleProportionallyDown
    label.font = .menuFont(ofSize: 0)
    label.lineBreakMode = .byClipping
    subviews = [selection, icon, label]
    addTrackingArea(
      NSTrackingArea(
        rect: .zero,
        options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect, .enabledDuringMouseDrag],
        owner: self))
    setAccessibilityElement(true)
    setAccessibilityRole(.menuItem)
    update()

    // The menu treats this width as the minimum and stretches the row to fit.
    frame.size = NSSize(width: naturalWidth, height: metrics.rowHeight)
    autoresizingMask = .width
  }

  @available(*, unavailable)
  required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

  /// Call after changing the item. AppKit does not redraw a custom row for it.
  func update() {
    guard let item else { return }
    label.stringValue = item.title
    if iconColumn == nil {
      icon.image = item.state == .on ? metrics.checkmark : nil
      iconWidth = icon.image?.size.width ?? 0
    }
    setAccessibilityLabel(item.accessibilityLabel() ?? item.title)
    setAccessibilityEnabled(item.isEnabled)
    setAccessibilitySelected(item.state == .on)
    needsLayout = true
    needsDisplay = true
  }

  override func layout() {
    super.layout()
    selection.frame = bounds.insetBy(dx: metrics.selectionInset, dy: 0)
    // A label pads its text by 2 points on each side.
    let labelHeight = label.intrinsicContentSize.height
    label.frame = NSRect(
      x: textStart - 2, y: ((bounds.height - labelHeight) / 2).rounded(),
      width: max(0, bounds.width - textStart - metrics.inset + 4), height: labelHeight)
    // A checkmark ends 3 points before the label.
    let iconStart = iconColumn.map { metrics.inset + ($0 - iconWidth) / 2 }
      ?? label.frame.minX - 3 - iconWidth
    icon.frame = NSRect(x: iconStart, y: 0, width: iconWidth, height: bounds.height)
  }

  // The menu redraws a row whenever its highlight changes, by mouse or keyboard.
  override func viewWillDraw() {
    super.viewWillDraw()
    let isEnabled = item?.isEnabled == true
    let isSelected = isEnabled && isHighlighted
    selection.isHidden = !isSelected
    let color: NSColor =
      isSelected ? .selectedMenuItemTextColor : isEnabled ? .labelColor : .disabledControlTextColor
    let titleColor = item?.attributedTitle?.attribute(
      .foregroundColor, at: 0, effectiveRange: nil) as? NSColor
    label.textColor = isSelected ? color : titleColor ?? color
    icon.contentTintColor = color
  }

  // Drawing nothing here still makes AppKit treat the row as a view that draws.
  override func draw(_ dirtyRect: NSRect) {}

  // Fall back to the pointer when the menu reports no highlighted item.
  private var isHighlighted: Bool {
    guard let item else { return false }
    return item.isHighlighted || (isHovered && item.menu?.highlightedItem == nil)
  }

  override func viewDidMoveToWindow() {
    super.viewDidMoveToWindow()
    isHovered = false
    needsDisplay = true
  }

  override func mouseEntered(with event: NSEvent) {
    isHovered = true
    needsDisplay = true
  }

  override func mouseExited(with event: NSEvent) {
    isHovered = false
    needsDisplay = true
  }

  // Keep the label and icon from receiving clicks.
  override func hitTest(_ point: NSPoint) -> NSView? {
    super.hitTest(point) == nil ? nil : self
  }

  // The second click of a double-click must not undo the first.
  override func mouseUp(with event: NSEvent) {
    guard event.clickCount < 2, bounds.contains(convert(event.locationInWindow, from: nil))
    else { return }
    choose()
  }

  // The menu makes the highlighted row first responder. Keys that the row
  // does not handle go back to the menu for navigation.
  override var acceptsFirstResponder: Bool { item?.isHighlighted == true }

  override func keyDown(with event: NSEvent) {
    switch event.charactersIgnoringModifiers {
    case "\r", "\u{3}", " ":
      if !event.isARepeat { choose() }
    default:
      super.keyDown(with: event)
    }
  }

  override func accessibilityChildren() -> [Any]? { [] }

  override func accessibilityPerformPress() -> Bool { choose() }

  @discardableResult
  private func choose() -> Bool {
    guard let item, item.isEnabled, let action = item.action else { return false }
    return NSApp.sendAction(action, to: item.target, from: item)
  }
}

/// Measures native menu rows, whose spacing differs between macOS versions.
@MainActor
struct MenuRowMetrics {
  static let native = MenuRowMetrics()

  let rowHeight: CGFloat
  let inset: CGFloat
  let stateAdvance: CGFloat
  let imageGap: CGFloat
  let selectionInset: CGFloat = 5
  let selectionRadius: CGFloat
  let checkmark: NSImage?
  private let plainWidth: CGFloat

  private init() {
    let plain = Self.menuSize(Self.sample())
    plainWidth = plain.width
    rowHeight = Self.menuSize(Self.sample(), Self.sample()).height - plain.height
    inset = (plain.width - Self.textWidth(Self.sample().title)) / 2
    let checked = Self.sample()
    checked.state = .on
    stateAdvance = Self.menuSize(checked).width - plain.width
    let imageWidth: CGFloat = 10
    imageGap = Self.menuSize(Self.sample(NSImage(size: NSSize(width: imageWidth, height: imageWidth))))
      .width - plain.width - imageWidth
    if #available(macOS 26, *) { selectionRadius = 7 } else { selectionRadius = 4 }
    checkmark = NSImage(named: NSImage.menuOnStateTemplateName)?.withSymbolConfiguration(
      .init(pointSize: NSFont.menuFont(ofSize: 0).pointSize, weight: .bold, scale: .small))
    checkmark?.isTemplate = true
  }

  /// The width at which a native row draws this image.
  func imageWidth(_ image: NSImage) -> CGFloat {
    Self.menuSize(Self.sample(image)).width - plainWidth - imageGap
  }

  /// A column just wide enough for any of these symbols.
  func iconColumn(for symbolNames: [String]) -> CGFloat {
    symbolNames.compactMap(Self.symbol).map(imageWidth).max() ?? 0
  }

  /// The width of a native menu whose rows have these titles and open submenus.
  static func submenuWidth(for titles: [String]) -> CGFloat {
    let menu = NSMenu()
    for title in titles {
      menu.addItem(withTitle: title, action: nil, keyEquivalent: "").submenu = NSMenu()
    }
    return menu.size.width
  }

  static func symbol(_ name: String) -> NSImage? {
    let image = NSImage(systemSymbolName: name, accessibilityDescription: nil)
    image?.isTemplate = true
    return image
  }

  static func textWidth(_ title: String) -> CGFloat {
    ceil((title as NSString).size(withAttributes: [.font: NSFont.menuFont(ofSize: 0)]).width)
  }

  private static func sample(_ image: NSImage? = nil) -> NSMenuItem {
    let item = NSMenuItem(title: "Liddddd", action: nil, keyEquivalent: "")
    item.image = image
    return item
  }

  private static func menuSize(_ items: NSMenuItem...) -> NSSize {
    let menu = NSMenu()
    menu.items = items
    return menu.size
  }
}
