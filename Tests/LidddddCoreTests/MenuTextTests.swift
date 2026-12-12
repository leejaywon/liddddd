import Foundation
import LidddddCore
import XCTest

final class MenuTextTests: XCTestCase {
  func testCountdownUsesLocaleAndRoundsMinutesUp() throws {
    let utc = TimeZone(secondsFromGMT: 0)!
    let now = Date(timeIntervalSince1970: 16 * 3600 + 89)
    let result = try XCTUnwrap(
      MenuText.countdown(
        remainingSeconds: 28 * 60 + 31, now: now, locale: Locale(identifier: "en_US"), timeZone: utc)
    )
    let normalized = result.replacingOccurrences(of: "\u{202F}", with: " ")
      .replacingOccurrences(of: "\u{00A0}", with: " ")
    XCTAssertEqual(normalized, "Stops at 4:30 PM · 29 min left")

    func countdown(_ seconds: TimeInterval) -> String? {
      MenuText.countdown(
        remainingSeconds: seconds, now: now, locale: Locale(identifier: "en_GB"), timeZone: utc)
    }
    XCTAssertEqual(countdown(3 * 3600 + 11 * 60 + 29), "Stops at 19:12 · 3 hr 12 min left")
    XCTAssertEqual(countdown(3600), "Stops at 17:01 · 1 hr left")
    XCTAssertEqual(countdown(60), "Stops at 16:02 · 1 min left")
    XCTAssertEqual(countdown(59.9), "Stops in less than 1 min")
    XCTAssertEqual(countdown(-1), "Stops in less than 1 min")
    XCTAssertNil(countdown(.infinity))
  }

  func testOnlyRecognizedAutomaticStopsHaveText() {
    let reasons = [
      ("expired", "time limit reached"),
      ("batteryFloor", "battery reached 30%"),
      ("batteryUnavailable", "battery level could not be read"),
      ("rebooted", "your Mac restarted"),
      ("sleepSettingChanged", "another app changed the sleep setting"),
      ("thermalSerious", "your Mac got too hot"),
      ("thermalCritical", "your Mac got too hot"),
      ("temperatureLimit", "your Mac got too hot"),
      ("stateCorrupted", "saved session was damaged"),
    ]
    for (reason, text) in reasons {
      XCTAssertEqual(MenuText.stopReason(reason, batteryFloor: 30), "Stopped: \(text)")
    }
    XCTAssertEqual(MenuText.stopReason("batteryFloor", batteryFloor: nil), "Stopped: battery was low")
    for reason in [nil, "user", "other", "Helper stopped"] {
      XCTAssertNil(MenuText.stopReason(reason, batteryFloor: 20))
    }
  }
}
