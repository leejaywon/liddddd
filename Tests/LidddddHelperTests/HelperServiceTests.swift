import Darwin
import Foundation
import LidddddCore
import XCTest

@testable import LidddddHelper

final class HelperServiceTests: XCTestCase {
  func testFailedStartPersistsRollbackAndRecoveryRetriesIt() throws {
    let fixture = try Fixture()
    let power = FakePower()
    power.failAfterDisabling = true
    power.failBeforeRestoring = true
    let service = fixture.service(power)
    XCTAssertFalse(try start(service).success)
    XCTAssertEqual(power.setting, .disabled)
    XCTAssertEqual(try fixture.pendingReason(), .startFailed)

    let recoveredPower = FakePower()
    recoveredPower.setting = .disabled
    let recovered = fixture.service(recoveredPower)
    recovered.checkSafety()
    XCTAssertEqual(recoveredPower.setting, .enabled)
    try fixture.assertMissing()
  }

  func testAssertionFailureRollsBackEvenWhenRestoreCommandReportsAnError() throws {
    let fixture = try Fixture()
    let power = FakePower()
    power.failAssertion = true
    power.failAfterRestoring = true
    let service = fixture.service(power)

    XCTAssertFalse(try start(service).success)
    XCTAssertEqual(power.writes, [true, false])
    XCTAssertEqual(power.setting, .enabled)
    try fixture.assertMissing()
  }

  func testUnknownReadBackKeepsRecordAndAssertionUntilRetry() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertTrue(try start(service).success)
    power.onRead = { .unknown }

    XCTAssertFalse(try call(service.stop).success)
    XCTAssertEqual(try fixture.pendingReason(), .user)
    XCTAssertTrue(power.hasAssertion)
    power.onRead = nil

    service.checkSafety()
    XCTAssertFalse(power.hasAssertion)
    try fixture.assertMissing()
  }

  func testReadBackReleasesAssertionEvenIfDeletionFails() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertTrue(try start(service).success)
    let saved = fixture.directory.appendingPathComponent("saved.json")
    power.onRead = {
      try FileManager.default.moveItem(at: fixture.stateFile, to: saved)
      try FileManager.default.createDirectory(
        at: fixture.stateFile, withIntermediateDirectories: false)
      return .enabled
    }

    XCTAssertFalse(try call(service.stop).success)
    XCTAssertFalse(power.hasAssertion)
    XCTAssertEqual(power.writes, [true, false])

    power.onRead = nil
    try FileManager.default.removeItem(at: fixture.stateFile)
    try FileManager.default.moveItem(at: saved, to: fixture.stateFile)
    XCTAssertEqual(try fixture.pendingReason(), .user)
    power.setting = .disabled
    service.checkSafety()
    try fixture.assertMissing()
    XCTAssertEqual(power.writes, [true, false])
    XCTAssertEqual(try call(service.status).status.ownership, .external)
  }

  func testExpiryStillLatchesWhenPowerReadFailsAcrossDeadline() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertEqual(try start(service).status.remainingSeconds, 900)
    fixture.bootSeconds = 999
    XCTAssertEqual(try call(service.status).status.remainingSeconds, 1)
    power.onRead = {
      fixture.bootSeconds = 1_000
      throw CommandError.timedOut
    }
    service.checkSafety()

    XCTAssertEqual(try fixture.pendingReason(), .expired)
    XCTAssertEqual(power.writes, [true, false])
    power.onRead = nil
    service.checkSafety()
    XCTAssertEqual(try call(service.status).status.lastStopReason, "expired")
    try fixture.assertMissing()
  }

  func testSleepInclusiveDeadlineSurvivesHelperRestartAndExpires() throws {
    let fixture = try Fixture()
    let power = FakePower()
    XCTAssertEqual(try start(fixture.service(power)).status.remainingSeconds, 900)

    // Elapsed time can jump between observations when the Mac was asleep.
    fixture.bootSeconds += 600
    let resumed = fixture.service(power)
    XCTAssertEqual(try call(resumed.status).status.remainingSeconds, 300)
    fixture.bootSeconds += 301
    resumed.checkSafety()

    let status = try call(resumed.status).status
    XCTAssertFalse(status.isActive)
    XCTAssertEqual(status.lastStopReason, "expired")
    XCTAssertEqual(power.setting, .enabled)
    try fixture.assertMissing()
  }

  func testOldUptimeRecordRestoresSleepWithoutUsingItsDeadline() throws {
    let fixture = try Fixture()
    let oldRecord = Data(
      #"{"batteryFloor":20,"bootSessionIdentifier":"boot","startSystemUptime":100,"endSystemUptime":1000}"#.utf8)
    _ = try fixture.store.load()
    try oldRecord.write(to: fixture.stateFile)
    let power = FakePower()
    power.setting = .disabled
    let service = fixture.service(power)
    service.checkSafety()

    let status = try call(service.status).status
    XCTAssertEqual(status.lastStopReason, "stateCorrupted")
    XCTAssertEqual(status.ownership, .normal)
    XCTAssertEqual(power.writes, [false])
    try fixture.assertMissing()
  }

  func testBatteryAndThermalSafetyStillLatchWhenPowerReadsFail() throws {
    for expected in [
      StopReason.batteryUnavailable, .batteryFloor, .thermalCritical, .temperatureLimit,
    ] {
      let fixture = try Fixture()
      let power = FakePower()
      let service = fixture.service(power)
      XCTAssertTrue(try start(service).success)
      power.onRead = { throw CommandError.failed }

      switch expected {
      case .batteryUnavailable:
        power.batteryReading = .unavailable(hasInternalBattery: true)
        service.checkSafety()
        service.checkSafety()
        // Status reads do not accelerate the consecutive safety samples.
        _ = try call(service.status)
        XCTAssertNil(try fixture.pendingReason())
      case .batteryFloor: power.batteryReading = .available(20)
      case .thermalCritical: power.thermal = .critical
      case .temperatureLimit: power.temperature = 90
      default: XCTFail("Unexpected reason")
      }

      service.checkSafety()
      XCTAssertEqual(try fixture.pendingReason(), expected)
      XCTAssertEqual(power.writes, [true, false])
    }
  }

  func testCorruptionAndRebootRestoreSleep() throws {
    let fixture = try Fixture()
    let power = FakePower()
    power.setting = .disabled
    let service = fixture.service(power)
    _ = try fixture.store.load()
    try Data("not JSON".utf8).write(to: fixture.stateFile)

    service.checkSafety()
    XCTAssertEqual(power.setting, .enabled)
    XCTAssertEqual(try call(service.status).status.lastStopReason, "stateCorrupted")
    try fixture.assertMissing()

    let oldRecord = SessionRecord(
      batteryFloor: 20, bootSessionIdentifier: "old-boot", startBootSeconds: 200,
      endBootSeconds: 1_100
    )
    try fixture.store.save(.active(oldRecord))
    power.setting = .disabled
    let rebooted = fixture.service(power)
    rebooted.checkSafety()
    XCTAssertEqual(try call(rebooted.status).status.lastStopReason, "rebooted")
    try fixture.assertMissing()
  }

  func testBatteryStopFloorSurvivesHelperRestart() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertTrue(try call {
      service.start(durationSeconds: 900, batteryFloor: 30, withReply: $0)
    }.success)

    power.batteryReading = .available(29)
    service.checkSafety()

    let status = try call(fixture.service(power).status).status
    XCTAssertEqual(status.lastStopReason, "batteryFloor")
    XCTAssertEqual(status.lastStopBatteryFloor, 30)
    XCTAssertFalse(status.isActive)
  }

  func testIOErrorBlocksStartUntilStoreCanBeLoaded() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    try FileManager.default.createSymbolicLink(
      at: fixture.directory, withDestinationURL: fixture.root)
    XCTAssertThrowsError(try fixture.store.load())
    XCTAssertFalse(try start(service).success)
    XCTAssertEqual(power.writes, [])

    try FileManager.default.removeItem(at: fixture.directory)
    service.checkSafety()
    XCTAssertTrue(try start(service).success)
  }

  func testRemovalRequiresConfirmationCleanupAndLocksOutStart() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    power.setting = .disabled
    XCTAssertFalse(try call(service.prepareForRemoval).success)
    XCTAssertEqual(power.writes, [])  // Leave sleep settings owned by other software alone.
    power.setting = .enabled
    XCTAssertTrue(try start(service).success)
    power.onRead = { .unknown }
    XCTAssertFalse(try call(service.prepareForRemoval).success)
    XCTAssertEqual(try fixture.pendingReason(), .user)

    power.onRead = nil
    let stagingFile = fixture.directory.appendingPathComponent(".active-session.json.\(UUID())")
    try Data("interrupted write".utf8).write(to: stagingFile)
    XCTAssertTrue(try call(service.prepareForRemoval).success)
    XCTAssertFalse(FileManager.default.fileExists(atPath: fixture.directory.path))
    XCTAssertFalse(try start(service).success)
    XCTAssertEqual(power.writes, [true, false, false])
    XCTAssertFalse(FileManager.default.fileExists(atPath: fixture.directory.path))
  }

  func testRemovalLeaseExpiresIfHelperRemainsRunning() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertTrue(try call(service.prepareForRemoval).success)

    fixture.bootSeconds += 29
    XCTAssertFalse(try start(service).success)
    XCTAssertFalse(try call(service.restoreNormalSleep).success)
    XCTAssertEqual(power.writes, [])

    fixture.bootSeconds += 1
    XCTAssertTrue(try start(service).success)
    XCTAssertEqual(power.setting, .disabled)
  }

  func testRestoreNormalSleepRetriesFailedExternalRestore() throws {
    let fixture = try Fixture()
    let power = FakePower()
    power.setting = .disabled
    power.failBeforeRestoring = true
    let service = fixture.service(power)
    XCTAssertEqual(try call(service.status).status.ownership, .external)
    XCTAssertFalse(try call(service.restoreNormalSleep).success)
    XCTAssertEqual(try fixture.pendingReason(), .user)

    power.failBeforeRestoring = false
    let restored = try call(service.restoreNormalSleep)
    XCTAssertTrue(restored.success)
    XCTAssertEqual(restored.status.ownership, .normal)
    XCTAssertEqual(power.writes, [false, false])
    try fixture.assertMissing()

    XCTAssertTrue(try call(service.restoreNormalSleep).success)
    XCTAssertEqual(power.writes, [false, false])
  }

  func testStatusStopsWhenSleepIsAlreadyEnabled() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertTrue(try start(service).success)
    power.setting = .enabled

    let status = try call(service.status).status
    XCTAssertEqual(status.ownership, .normal)
    XCTAssertFalse(status.isActive)
    XCTAssertEqual(status.lastStopReason, "sleepSettingChanged")
    XCTAssertFalse(power.hasAssertion)
    XCTAssertEqual(power.writes, [true])
    try fixture.assertMissing()
  }

  func testIdleStopAndRemovalReadCurrentSleepSetting() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertEqual(try call(service.status).status.ownership, .normal)

    power.setting = .disabled
    let stop = try call(service.stop)
    XCTAssertTrue(stop.success)
    XCTAssertEqual(stop.status.ownership, .external)
    XCTAssertFalse(try call(service.prepareForRemoval).success)

    power.setting = .enabled
    let removal = try call(service.prepareForRemoval)
    XCTAssertTrue(removal.success)
    XCTAssertEqual(removal.status.ownership, .normal)
    XCTAssertEqual(power.writes, [])
  }

  func testShutdownDeadlineLeavesPendingRecordForRecovery() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    XCTAssertTrue(try start(service).success)

    XCTAssertFalse(service.stopForShutdown(deadline: DispatchTime(uptimeNanoseconds: 1)))
    XCTAssertEqual(try fixture.pendingReason(), .helperShutdown)
    XCTAssertEqual(power.setting, .disabled)
    XCTAssertTrue(service.stopForShutdown(deadline: .now() + .seconds(5)))
    XCTAssertEqual(power.setting, .enabled)
    try fixture.assertMissing()
    XCTAssertFalse(try start(service).success)
  }

  func testStartDistinguishesBatteryInventoryAndReadFailures() throws {
    let fixture = try Fixture()
    let power = FakePower()
    let service = fixture.service(power)
    power.batteryReading = .absent
    let absent = try start(service)
    XCTAssertFalse(absent.success)
    XCTAssertFalse(absent.status.hasInternalBattery)
    XCTAssertEqual(absent.message, "Liddddd needs a MacBook. This Mac has no battery.")

    power.batteryReading = .unavailable(hasInternalBattery: true)
    let unreadable = try start(service)
    XCTAssertFalse(unreadable.success)
    XCTAssertTrue(unreadable.status.hasInternalBattery)
    XCTAssertEqual(unreadable.message, "Liddddd could not check your battery level.")
    XCTAssertEqual(power.writes, [])
  }

  func testStoreRepairsDirectoryModeAndWritesPrivateFiles() throws {
    let fixture = try Fixture()
    try FileManager.default.createDirectory(
      at: fixture.directory, withIntermediateDirectories: false,
      attributes: [.posixPermissions: 0o755])
    let service = fixture.service(FakePower())
    XCTAssertTrue(try start(service).success)
    XCTAssertEqual(try mode(of: fixture.directory), 0o700)
    XCTAssertEqual(try mode(of: fixture.stateFile), 0o600)
    XCTAssertTrue(try call(service.stop).success)
    XCTAssertEqual(try mode(of: fixture.directory.appendingPathComponent("last-stop.json")), 0o600)
  }

  private func mode(of url: URL) throws -> Int? {
    try FileManager.default.attributesOfItem(atPath: url.path)[.posixPermissions] as? Int
  }

  private func start(_ service: HelperService) throws -> HelperReply {
    try call { service.start(durationSeconds: 900, batteryFloor: 20, withReply: $0) }
  }

  private func call(_ operation: (@escaping (Data) -> Void) -> Void) throws -> HelperReply {
    var response: Data?
    operation { response = $0 }
    return try HelperCodec.decode(XCTUnwrap(response))
  }
}

private final class Fixture {
  let root: URL
  var directory: URL { root.appendingPathComponent("state", isDirectory: true) }
  var stateFile: URL { directory.appendingPathComponent("active-session.json") }
  var store: SessionStore { SessionStore(directory: directory, owner: getuid()) }
  var bootSeconds: TimeInterval = 100

  init() throws {
    root = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    try FileManager.default.createDirectory(at: root, withIntermediateDirectories: false)
  }

  deinit {
    try? FileManager.default.removeItem(at: root)
  }

  func service(_ power: FakePower) -> HelperService {
    HelperService(
      power: power, store: store, bootSessionIdentifier: "boot", bootSeconds: { self.bootSeconds })
  }

  func pendingReason() throws -> StopReason? {
    guard case .stored(let stored) = try store.load() else {
      XCTFail("Expected a stored session")
      return nil
    }
    return stored.pendingStopReason
  }

  func assertMissing(file: StaticString = #filePath, line: UInt = #line) throws {
    guard case .missing = try store.load() else {
      return XCTFail("Expected the session file to be removed", file: file, line: line)
    }
  }
}

private final class FakePower: PowerControlling {
  var setting: SleepSetting = .enabled
  var batteryReading = BatteryReading.available(80)
  var thermal = SafetyThermalState.nominal
  var temperature: Double?
  var writes: [Bool] = []
  var hasAssertion = false
  var failAssertion = false
  var failAfterDisabling = false
  var failBeforeRestoring = false
  var failAfterRestoring = false
  var onRead: (() throws -> SleepSetting)?

  func sleepSetting(deadline: DispatchTime) throws -> SleepSetting {
    guard DispatchTime.now() < deadline else { throw CommandError.timedOut }
    if let onRead { return try onRead() }
    return setting
  }

  func writeSleepDisabled(_ disabled: Bool, deadline: DispatchTime) throws {
    guard DispatchTime.now() < deadline else { throw CommandError.timedOut }
    writes.append(disabled)
    if !disabled, failBeforeRestoring { throw CommandError.failed }
    setting = disabled ? .disabled : .enabled
    if disabled ? failAfterDisabling : failAfterRestoring { throw CommandError.failed }
  }

  func battery() -> BatteryReading { batteryReading }
  func thermalState() -> SafetyThermalState { thermal }
  func maximumDieTemperatureCelsius() -> Double? { temperature }

  func beginIdleSleepAssertion() throws {
    if failAssertion { throw PowerError.assertionFailed }
    hasAssertion = true
  }

  func endIdleSleepAssertion() {
    hasAssertion = false
  }
}
