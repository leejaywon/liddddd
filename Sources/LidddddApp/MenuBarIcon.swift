import AppKit
import LidddddCore

enum MenuBarIconState: Equatable {
  case off
  case on
  case attention

  var tooltip: String {
    switch self {
    case .off: "Liddddd is off"
    case .on: "Liddddd is on"
    case .attention: "Liddddd needs attention"
    }
  }
}

enum MenuBarIcon {
  static func image(for state: MenuBarIconState) -> NSImage {
    let size = NSSize(width: state == .attention ? 28 : 18, height: 18)
    let triangle = state == .attention
      ? NSImage(systemSymbolName: "exclamationmark.triangle.fill", accessibilityDescription: nil)
      : nil
    let image = NSImage(size: size, flipped: false) { _ in
      let centers = pentagonCenters()
      let dotRadius: CGFloat = 1.45

      NSColor.labelColor.setFill()
      NSColor.labelColor.setStroke()

      for center in centers {
        let dot = NSBezierPath(
          ovalIn: NSRect(
            x: center.x - dotRadius,
            y: center.y - dotRadius,
            width: dotRadius * 2,
            height: dotRadius * 2
          )
        )

        if state == .on {
          dot.fill()
        } else {
          dot.lineWidth = 1
          dot.stroke()
        }
      }

      if let triangle {
        let width: CGFloat = 10
        let height = width * triangle.size.height / triangle.size.width
        triangle.draw(in: NSRect(x: 18, y: (size.height - height) / 2, width: width, height: height))
      }
      return true
    }
    image.isTemplate = true
    image.accessibilityDescription = LidddddConstants.productName
    return image
  }

  private static func pentagonCenters() -> [NSPoint] {
    let center = NSPoint(x: 9, y: 9.35)
    let circumradius: CGFloat = 5.4

    return (0..<5).map { index in
      let angle = -CGFloat.pi / 2 + CGFloat(index) * 2 * CGFloat.pi / 5
      return NSPoint(
        x: center.x + cos(angle) * circumradius,
        y: center.y + sin(angle) * circumradius
      )
    }
  }
}
