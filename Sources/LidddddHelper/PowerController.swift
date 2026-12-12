import Foundation
import IOKit.ps
import IOKit.pwr_mgt
import LidddddCore

enum BatteryReading {
  case absent
  case unavailable(hasInternalBattery: Bool)
  case available(Int)

  var percent: Int? {
    if case .available(let percent) = self { return percent }
    return nil
  }

  var hasInternalBattery: Bool {
    switch self {
    case .absent: false
    case .unavailable(let hasInternalBattery): hasInternalBattery
    case .available: true
    }
  }
}

protocol PowerControlling {
  func sleepSetting(deadline: DispatchTime) throws -> SleepSetting
  func writeSleepDisabled(_ disabled: Bool, deadline: DispatchTime) throws
  func battery() -> BatteryReading
  func thermalState() -> SafetyThermalState
  func maximumDieTemperatureCelsius() -> Double?
  func beginIdleSleepAssertion() throws
  func endIdleSleepAssertion()
}

final class PowerController: PowerControlling {
  private var assertionID: IOPMAssertionID?
  private var sawInternalBattery = false
  private let temperatureSensor = TemperatureSensor()

  func sleepSetting(deadline: DispatchTime) throws -> SleepSetting {
    let result = try CommandRunner.run("/usr/bin/pmset", arguments: ["-g"], deadline: deadline)
    guard result.terminationStatus == 0 else { throw CommandError.failed }
    guard !result.outputWasTruncated else { return .unknown }
    return PowerSettingsParser.sleepSetting(in: result.standardOutput)
  }

  func writeSleepDisabled(_ disabled: Bool, deadline: DispatchTime) throws {
    let result = try CommandRunner.run(
      "/usr/bin/pmset", arguments: ["-a", "disablesleep", disabled ? "1" : "0"], deadline: deadline
    )
    guard result.terminationStatus == 0 else { throw CommandError.failed }
  }

  func battery() -> BatteryReading {
    let info: Unmanaged<CFTypeRef>? = IOPSCopyPowerSourcesInfo()
    guard let snapshot = info?.takeRetainedValue() else {
      return .unavailable(hasInternalBattery: sawInternalBattery)
    }
    let list: Unmanaged<CFArray>? = IOPSCopyPowerSourcesList(snapshot)
    guard let sources = list?.takeRetainedValue() as? [AnyObject] else {
      return .unavailable(hasInternalBattery: sawInternalBattery)
    }

    var incomplete = false
    for source in sources {
      guard
        let description = IOPSGetPowerSourceDescription(snapshot, source)?.takeUnretainedValue()
          as? [String: Any],
        let type = description[kIOPSTypeKey] as? String
      else {
        incomplete = true
        continue
      }
      guard type == kIOPSInternalBatteryType else { continue }
      sawInternalBattery = true
      if let current = description[kIOPSCurrentCapacityKey] as? Int,
        let maximum = description[kIOPSMaxCapacityKey] as? Int,
        maximum > 0, (0...maximum).contains(current)
      {
        return .available(Int((Double(current) / Double(maximum) * 100).rounded()))
      }
    }
    return incomplete || sawInternalBattery
      ? .unavailable(hasInternalBattery: sawInternalBattery) : .absent
  }

  func thermalState() -> SafetyThermalState {
    switch ProcessInfo.processInfo.thermalState {
    case .nominal:
      .nominal
    case .fair:
      .fair
    case .serious:
      .serious
    case .critical:
      .critical
    @unknown default:
      .unknown
    }
  }

  func maximumDieTemperatureCelsius() -> Double? {
    temperatureSensor.maximumDieTemperatureCelsius()
  }

  func beginIdleSleepAssertion() throws {
    guard assertionID == nil else { return }

    var newID: IOPMAssertionID = 0
    let result = IOPMAssertionCreateWithName(
      kIOPMAssertionTypePreventUserIdleSystemSleep as CFString,
      IOPMAssertionLevel(kIOPMAssertionLevelOn),
      "Liddddd active safety session" as CFString,
      &newID
    )
    guard result == kIOReturnSuccess else {
      throw PowerError.assertionFailed
    }
    assertionID = newID
  }

  func endIdleSleepAssertion() {
    guard let assertionID else { return }
    IOPMAssertionRelease(assertionID)
    self.assertionID = nil
  }
}

enum PowerError: LocalizedError {
  case unreadableSetting
  case verificationFailed
  case assertionFailed

  var errorDescription: String? {
    switch self {
    case .unreadableSetting: "Could not read your Mac’s sleep setting."
    case .verificationFailed: "Could not confirm your Mac’s sleep setting."
    case .assertionFailed: "Could not keep your Mac awake."
    }
  }
}
