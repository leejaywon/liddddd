import Foundation
import LidddddCore
import Security
import XCTest

final class LidddddCoreTests: XCTestCase {
  func testPowerSettingsFixtures() {
    let currentSettings = """
      Currently in use:
       Sleep On Power Button 1
       hibernatefile /var/vm/sleepimage
       sleep 1 (sleep prevented by powerd, Liddddd)
       displaysleep 10
      """
    let systemSettings = "System-wide power settings:\n"
    XCTAssertEqual(PowerSettingsParser.sleepSetting(in: "SleepDisabled 0"), .enabled)
    XCTAssertEqual(PowerSettingsParser.sleepSetting(in: "SleepDisabled 1"), .disabled)
    XCTAssertEqual(PowerSettingsParser.sleepSetting(in: currentSettings), .enabled)
    XCTAssertEqual(
      PowerSettingsParser.sleepSetting(
        in: systemSettings + " SleepDisabled\t0\n" + currentSettings),
      .enabled
    )
    XCTAssertEqual(
      PowerSettingsParser.sleepSetting(
        in: systemSettings + " SleepDisabled\t1\n" + currentSettings),
      .disabled
    )
    for output in [
      "", "invalid pmset output", "Currently in use:\n", "Currently in use:\n sleep unknown",
      "SleepDisabled nope", "SleepDisabled 0 1", "SleepDisabled 1\nSleepDisabled 0\n",
      systemSettings + " SleepDisabled 2\n" + currentSettings,
      "invalid pmset output\n" + currentSettings,
      currentSettings + "\nwarning",
    ] {
      XCTAssertEqual(PowerSettingsParser.sleepSetting(in: output), .unknown, output)
    }
  }

  func testDurationAndBatteryFloorBounds() throws {
    try SessionPolicy.validate(duration: 900, batteryFloor: 10)
    try SessionPolicy.validate(duration: 28_800, batteryFloor: 40)
    for duration in [899.999, 28_800.001, .nan, .infinity, -.infinity] {
      XCTAssertThrowsError(try SessionPolicy.validate(duration: duration, batteryFloor: 20)) {
        XCTAssertEqual($0 as? PolicyError, .invalidDuration)
      }
    }
    for floor in [9, 41, 50] {
      XCTAssertThrowsError(try SessionPolicy.validate(duration: 900, batteryFloor: floor)) {
        XCTAssertEqual($0 as? PolicyError, .invalidBatteryFloor)
      }
    }
  }

  func testStoredRecordValidationAndRemainingTime() {
    var record = makeRecord()
    XCTAssertTrue(SessionPolicy.isValidRecord(record))
    XCTAssertEqual(SessionPolicy.remainingSeconds(for: record, bootSeconds: 101), 899)
    XCTAssertEqual(SessionPolicy.remainingSeconds(for: record, bootSeconds: 1_001), 0)
    record.batteryFloor = 41
    XCTAssertFalse(SessionPolicy.isValidRecord(record))
    record.batteryFloor = 40
    record.endBootSeconds = .infinity
    XCTAssertFalse(SessionPolicy.isValidRecord(record))
    record.endBootSeconds = 28_901
    XCTAssertFalse(SessionPolicy.isValidRecord(record))
    record.endBootSeconds = 999
    XCTAssertFalse(SessionPolicy.isValidRecord(record))
    record.endBootSeconds = 28_900
    XCTAssertTrue(SessionPolicy.isValidRecord(record))
    record.startBootSeconds = -.infinity
    XCTAssertFalse(SessionPolicy.isValidRecord(record))
    record.startBootSeconds = 100
    record.bootSessionIdentifier = ""
    XCTAssertFalse(SessionPolicy.isValidRecord(record))
  }

  func testStopConditionsAndThresholds() {
    XCTAssertEqual(evaluate(uptime: 999.999), .continueSession)
    XCTAssertEqual(evaluate(uptime: 1_000, setting: .unknown), .stop(.expired))
    XCTAssertEqual(evaluate(uptime: 1_001), .stop(.expired))
    XCTAssertEqual(evaluate(battery: 21), .continueSession)
    XCTAssertEqual(evaluate(battery: 20, setting: .unknown), .stop(.batteryFloor))
    XCTAssertEqual(evaluate(battery: 19), .stop(.batteryFloor))
    XCTAssertEqual(evaluate(thermal: .fair), .continueSession)
    XCTAssertEqual(evaluate(setting: .unknown, thermal: .serious), .stop(.thermalSerious))
    XCTAssertEqual(evaluate(thermal: .critical), .stop(.thermalCritical))
    XCTAssertEqual(evaluate(temperature: 89.999), .continueSession)
    XCTAssertEqual(evaluate(setting: .unknown, temperature: 90), .stop(.temperatureLimit))
    XCTAssertEqual(evaluate(temperature: 90.001), .stop(.temperatureLimit))
    XCTAssertEqual(evaluate(boot: "other-boot"), .stop(.rebooted))
    XCTAssertEqual(evaluate(boot: nil), .stop(.rebooted))
    XCTAssertEqual(evaluate(setting: .enabled), .stop(.sleepSettingChanged))
    XCTAssertEqual(evaluate(setting: .unknown), .continueSession)
    XCTAssertEqual(evaluate(uptime: 0, record: makeRecord(end: 28_800)), .continueSession)
    XCTAssertEqual(evaluate(uptime: 0, record: makeRecord(end: 28_801)), .stop(.stateCorrupted))

    for reason in [StopReason.user, .startFailed, .helperShutdown, .stateCorrupted] {
      var record = makeRecord()
      record.pendingStopReason = reason
      XCTAssertEqual(evaluate(uptime: 1_001, boot: "other-boot", record: record), .stop(reason))
    }
  }

  func testBatteryFailureThresholdAndReset() {
    var monitor = SessionPolicy.BatteryMonitor()
    for _ in 1...2 {
      monitor.observe(nil)
      XCTAssertEqual(evaluate(battery: nil, monitor: monitor), .continueSession)
    }
    monitor.observe(60)
    XCTAssertEqual(monitor.consecutiveFailures, 0)
    for _ in 1...2 {
      monitor.observe(nil)
      XCTAssertEqual(evaluate(battery: nil, monitor: monitor), .continueSession)
    }
    monitor.observe(nil)
    XCTAssertEqual(evaluate(battery: nil, monitor: monitor), .stop(.batteryUnavailable))
    monitor.observe(nil)
    XCTAssertEqual(evaluate(battery: nil, monitor: monitor), .stop(.batteryUnavailable))
  }

  func testDeveloperIDRequirementsForBothPeers() {
    for identifier in ["dev.jaewonlee.liddddd", "dev.jaewonlee.liddddd.helper"] {
      let expected = [
        "identifier \"\(identifier)\" and anchor apple generic",
        "certificate 1[field.1.2.840.113635.100.6.2.6] exists",
        "certificate leaf[field.1.2.840.113635.100.6.1.13] exists",
        "certificate leaf[subject.OU] = \"5KN745Q8QY\"",
      ].joined(separator: " and ")
      let requirementString = LidddddConstants.codeSigningRequirement(for: identifier)
      XCTAssertEqual(requirementString, expected)
      var requirement: SecRequirement?
      XCTAssertEqual(
        SecRequirementCreateWithString(requirementString as CFString, [], &requirement),
        errSecSuccess
      )
      XCTAssertNotNil(requirement)
    }
  }

  func testVersionEnvelopeSurvivesIncompatiblePayload() throws {
    let legacy = Data(#"{"protocolVersion":1,"helperVersion":"1.0.0","status":null}"#.utf8)
    let future = Data(#"{"protocolVersion":3,"helperVersion":"2.0.0","success":"changed"}"#.utf8)
    let changedVersion = Data(#"{"protocolVersion":2,"helperVersion":"1.0.0"}"#.utf8)
    for (data, version, helper) in [
      (legacy, 1, "1.0.0"), (future, 3, "2.0.0"), (changedVersion, 2, "1.0.0"),
    ] {
      XCTAssertThrowsError(try HelperCodec.decode(data)) {
        guard case HelperReplyError.updateRequired(let envelope) = $0 else {
          return XCTFail("Expected the update error, got \($0)")
        }
        XCTAssertEqual(envelope.protocolVersion, version)
        XCTAssertEqual(envelope.helperVersion, helper)
      }
    }

    var current = HelperReply(
      success: true,
      status: HelperStatus(
        ownership: .managed, isActive: true,
        hasInternalBattery: true, remainingSeconds: 900)
    )
    current.requestSequence = 42
    let decoded = try HelperCodec.decode(HelperCodec.encode(current))
    XCTAssertEqual(decoded.status, current.status)
    XCTAssertNil(decoded.requestSequence)
  }

  func testSafetyAcknowledgementsAcrossStatusVersions() throws {
    let old = Data(#"{"protocolVersion":1,"helperVersion":"1.0.0","success":true,"status":{}}"#.utf8)
    XCTAssertThrowsError(try HelperCodec.decode(old))
    XCTAssertTrue(try JSONDecoder().decode(HelperAcknowledgement.self, from: old).success)

    let failure = Data(#"{"success":false,"message":"The helper could not stop Liddddd."}"#.utf8)
    let reply = try JSONDecoder().decode(HelperAcknowledgement.self, from: failure)
    XCTAssertFalse(reply.success)
    XCTAssertEqual(reply.message, "The helper could not stop Liddddd.")
    XCTAssertThrowsError(
      try JSONDecoder().decode(HelperAcknowledgement.self, from: Data(#"{"status":{}}"#.utf8)))
  }

  func testOldStopRecordCanBeReadWithoutBatteryFloor() throws {
    let data = Data(#"{"reason":"batteryFloor","stoppedAt":0}"#.utf8)
    let record = try JSONDecoder().decode(StopEvent.self, from: data)
    XCTAssertEqual(record.reason, .batteryFloor)
    XCTAssertNil(record.batteryFloor)
  }

  func testMaintenanceReachabilityDistinguishesTimeoutsFromConnectionFailures() throws {
    XCTAssertEqual(HelperReachability(isEnabled: true, statusError: nil), .reachable)
    XCTAssertEqual(HelperReachability(isEnabled: false, statusError: nil), .unreachable)
    XCTAssertEqual(
      HelperReachability(isEnabled: true, statusError: HelperClientError.timedOut), .busy)
    XCTAssertEqual(
      HelperReachability(isEnabled: true, statusError: HelperClientError.connectionFailed),
      .unreachable)
    XCTAssertEqual(
      HelperReachability(isEnabled: true, statusError: HelperClientError.signatureRejected),
      .unreachable)
    XCTAssertEqual(
      HelperReachability(isEnabled: true, statusError: HelperClientError.invalidReply), .reachable)
    let legacy = Data(#"{"protocolVersion":1,"helperVersion":"1.0.0"}"#.utf8)
    let envelope = try JSONDecoder().decode(HelperReplyEnvelope.self, from: legacy)
    XCTAssertEqual(
      HelperReachability(isEnabled: true, statusError: HelperReplyError.updateRequired(envelope)),
      .reachable)
  }

  private func makeRecord(end: TimeInterval = 1_000) -> SessionRecord {
    SessionRecord(
      batteryFloor: 20, bootSessionIdentifier: "boot", startBootSeconds: 100,
      endBootSeconds: end
    )
  }

  private func evaluate(
    uptime: TimeInterval = 100,
    battery: Int? = 50,
    monitor: SessionPolicy.BatteryMonitor = .init(),
    boot: String? = "boot",
    setting: SleepSetting = .disabled,
    thermal: SafetyThermalState = .nominal,
    temperature: Double? = nil,
    record: SessionRecord? = nil
  ) -> SafetyDecision {
    SessionPolicy.evaluate(
      record: record ?? makeRecord(), bootSeconds: uptime, batteryPercent: battery,
      batteryMonitor: monitor, bootSessionIdentifier: boot, sleepSetting: setting,
      thermalState: thermal, temperatureCelsius: temperature
    )
  }
}
