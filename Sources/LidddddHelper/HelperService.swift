import Darwin
import Foundation
import LidddddCore
import os

final class HelperService: NSObject, LidddddHelperProtocol, @unchecked Sendable {
  private let lock = NSLock()
  private let power: any PowerControlling
  private let store: SessionStore
  private let bootSessionIdentifier: String?
  private let bootSeconds: () -> TimeInterval
  private let shuttingDown = OSAllocatedUnfairLock(initialState: false)

  private var session: StoredSession?
  private var stateLoaded = false
  private var stopReasonSaved = false
  private var sleepRestoredForPendingStop = false
  private var preparedForRemovalUntil: TimeInterval?
  private var safetyTimer: DispatchSourceTimer?
  private var batteryMonitor = SessionPolicy.BatteryMonitor()
  private var sleepSetting: SleepSetting = .unknown
  private var lastTemperatureCelsius: Double?
  private var lastStopEvent: StopEvent?

  init(
    power: any PowerControlling = PowerController(),
    store: SessionStore = SessionStore(),
    bootSessionIdentifier: String? = HelperService.currentBootSessionIdentifier(),
    bootSeconds: @escaping () -> TimeInterval = { BootClock.seconds }
  ) {
    self.power = power
    self.store = store
    self.bootSessionIdentifier = bootSessionIdentifier
    self.bootSeconds = bootSeconds
    super.init()
  }

  func status(withReply reply: @escaping (Data) -> Void) {
    respond(reply) {
      try loadStateIfNeeded()
      let setting = try readSleepSetting()
      guard setting != .unknown else { throw PowerError.unreadableSetting }
      if setting == .enabled, !sleepRestoredForPendingStop {
        try stopManagedSession(reason: .sleepSettingChanged, settingConfirmedEnabled: true)
      }
    }
  }

  func start(
    durationSeconds: Double,
    batteryFloor: Int,
    withReply reply: @escaping (Data) -> Void
  ) {
    respond(reply) {
      guard !isPreparedForRemoval else { throw ServiceError.preparedForRemoval }
      try SessionPolicy.validate(duration: durationSeconds, batteryFloor: batteryFloor)
      try loadStateIfNeeded()
      guard session == nil else { throw ServiceError.sessionExists }

      let battery = power.battery()
      if case .absent = battery { throw ServiceError.noBattery }
      guard let percent = battery.percent else { throw ServiceError.batteryUnavailable }
      guard percent > batteryFloor else { throw ServiceError.batteryAtFloor }

      switch try readSleepSetting() {
      case .disabled: throw ServiceError.externalSleepSetting
      case .unknown: throw PowerError.unreadableSetting
      case .enabled: break
      }

      let thermalState = power.thermalState()
      lastTemperatureCelsius = power.maximumDieTemperatureCelsius()
      guard thermalState != .serious, thermalState != .critical,
        lastTemperatureCelsius.map(SessionPolicy.evaluateTemperature) ?? .continueSession
          == .continueSession
      else { throw ServiceError.tooHot }
      guard let bootSessionIdentifier else { throw ServiceError.bootIdentifierUnavailable }

      let now = bootSeconds()
      let newSession = StoredSession.active(
        SessionRecord(
          batteryFloor: batteryFloor,
          bootSessionIdentifier: bootSessionIdentifier,
          startBootSeconds: now,
          endBootSeconds: now + durationSeconds
        ))
      do {
        try store.save(newSession)
      } catch {
        // Reload before trusting memory if a write failed after the rename.
        stateLoaded = false
        throw error
      }
      session = newSession
      stopReasonSaved = false
      batteryMonitor = SessionPolicy.BatteryMonitor()
      do {
        sleepSetting = .unknown
        try power.writeSleepDisabled(true, deadline: .distantFuture)
        guard try readSleepSetting() == .disabled else { throw PowerError.verificationFailed }
        try power.beginIdleSleepAssertion()
      } catch {
        try stopManagedSession(reason: .startFailed)
        throw error
      }

      lastStopEvent = nil
      try? store.clearLastStop()
    }
  }

  func stop(withReply reply: @escaping (Data) -> Void) {
    respond(reply) {
      try loadStateIfNeeded()
      if session == nil {
        _ = try? readSleepSetting()
      } else {
        try stopManagedSession(reason: .user)
      }
    }
  }

  func restoreNormalSleep(withReply reply: @escaping (Data) -> Void) {
    respond(reply) {
      guard !isPreparedForRemoval else { throw ServiceError.preparedForRemoval }
      try loadStateIfNeeded()
      if case .restore(.user) = session {
        try stopManagedSession(reason: .user)
        return
      }
      guard session == nil else { throw ServiceError.stopSessionFirst }
      if (try? readSleepSetting()) == .enabled { return }

      session = .restore(.user)
      // With no existing record, persist ownership before changing the setting.
      do {
        try store.save(.restore(.user))
      } catch {
        session = nil
        stateLoaded = false
        throw error
      }
      stopReasonSaved = true
      try stopManagedSession(reason: .user)
    }
  }

  func prepareForRemoval(withReply reply: @escaping (Data) -> Void) {
    respond(reply) {
      try loadStateIfNeeded()
      let needsReadBack = session == nil || sleepRestoredForPendingStop
      if session != nil {
        try stopManagedSession(reason: .user)
      }
      if needsReadBack {
        switch try readSleepSetting() {
        case .disabled: throw ServiceError.restoreBeforeRemoval
        case .unknown: throw PowerError.unreadableSetting
        case .enabled: break
        }
      }
      if !isPreparedForRemoval {
        try store.clearLastStop()
        try store.removeDirectoryIfEmpty()
        lastStopEvent = nil
      }
      // Keep the lease longer than launchd's 25-second termination window.
      preparedForRemovalUntil = bootSeconds() + 30
    }
  }

  private var isPreparedForRemoval: Bool {
    guard let preparedForRemovalUntil else { return false }
    return bootSeconds() < preparedForRemovalUntil
  }

  func stopForShutdown(deadline: DispatchTime) -> Bool {
    shuttingDown.withLock { $0 = true }
    return lock.withLock {
      do {
        try stopManagedSession(reason: .helperShutdown, deadline: deadline)
        return true
      } catch {
        return false
      }
    }
  }

  func checkSafety() {
    lock.withLock {
      guard !shuttingDown.withLock({ $0 }) else { return }
      defer { updateSafetyTimer() }
      do {
        try loadStateIfNeeded()
        if let reason = session?.pendingStopReason {
          try stopManagedSession(reason: reason)
        } else if case .active(let record) = session {
          try checkActiveSession(record)
        }
      } catch {
        // Retain the pending session or retry loading it on the next tick.
      }
    }
  }

  private func checkActiveSession(_ record: SessionRecord) throws {
    let battery = power.battery().percent
    batteryMonitor.observe(battery)
    let thermal = power.thermalState()
    lastTemperatureCelsius = power.maximumDieTemperatureCelsius()

    func decision(_ setting: SleepSetting) -> SafetyDecision {
      SessionPolicy.evaluate(
        record: record,
        bootSeconds: bootSeconds(),
        batteryPercent: battery,
        batteryMonitor: batteryMonitor,
        bootSessionIdentifier: bootSessionIdentifier,
        sleepSetting: setting,
        thermalState: thermal,
        temperatureCelsius: lastTemperatureCelsius
      )
    }

    if case .stop(let reason) = decision(.unknown) {
      try stopManagedSession(reason: reason)
      return
    }

    let setting = (try? readSleepSetting()) ?? .unknown
    if case .stop(let reason) = decision(setting) {
      try stopManagedSession(reason: reason, settingConfirmedEnabled: setting == .enabled)
      return
    }

    do {
      try power.beginIdleSleepAssertion()
    } catch {
      try stopManagedSession(reason: .startFailed)
    }
  }

  private func loadStateIfNeeded() throws {
    guard !stateLoaded else { return }
    switch try store.load() {
    case .missing:
      session = nil
    case .stored(let stored):
      session = stored
      stopReasonSaved = stored.pendingStopReason != nil
    case .corrupt:
      session = .restore(.stateCorrupted)
      stopReasonSaved = false
    }
    lastStopEvent = try? store.loadLastStop()
    stateLoaded = true
  }

  private func stopManagedSession(
    reason: StopReason,
    deadline: DispatchTime = .distantFuture,
    settingConfirmedEnabled: Bool = false
  ) throws {
    try loadStateIfNeeded()
    guard let current = session else { return }
    let reason = current.pendingStopReason ?? reason
    if !stopReasonSaved {
      if case .active(var record) = current {
        record.pendingStopReason = reason
        session = .active(record)
      }
      // On a failed save, keep the original on-disk evidence and retry the
      // pending reason on the next tick. Restoring sleep still takes priority.
      do {
        if let session { try store.save(session) }
        stopReasonSaved = true
      } catch {}
    }

    if !sleepRestoredForPendingStop {
      if !settingConfirmedEnabled {
        sleepSetting = .unknown
        var writeError: Error?
        do {
          try power.writeSleepDisabled(false, deadline: deadline)
        } catch {
          writeError = error
        }
        // A command that reports failure can still have changed the setting.
        guard try readSleepSetting(deadline: deadline) == .enabled else {
          throw writeError ?? PowerError.verificationFailed
        }
      }
      power.endIdleSleepAssertion()
      sleepRestoredForPendingStop = true
    }

    try store.clear()
    session = nil
    stopReasonSaved = false
    sleepRestoredForPendingStop = false
    let batteryFloor: Int?
    if reason == .batteryFloor, case .active(let record) = current {
      batteryFloor = record.batteryFloor
    } else {
      batteryFloor = nil
    }
    let event = StopEvent(reason: reason, stoppedAt: Date(), batteryFloor: batteryFloor)
    lastStopEvent = event
    try? store.saveLastStop(event)
  }

  private func readSleepSetting(deadline: DispatchTime = .distantFuture) throws -> SleepSetting {
    sleepSetting = .unknown
    sleepSetting = try power.sleepSetting(deadline: deadline)
    return sleepSetting
  }

  private func updateSafetyTimer() {
    if stateLoaded, session == nil {
      safetyTimer?.cancel()
      safetyTimer = nil
    } else if safetyTimer == nil {
      let timer = DispatchSource.makeTimerSource(queue: .global(qos: .utility))
      timer.schedule(deadline: .now() + 5, repeating: 15)
      timer.setEventHandler { [weak self] in self?.checkSafety() }
      safetyTimer = timer
      timer.resume()
    }
  }

  private func respond(_ reply: (Data) -> Void, action: () throws -> Void) {
    let response = lock.withLock {
      guard !shuttingDown.withLock({ $0 }) else {
        return HelperReply(
          success: false,
          status: HelperStatus(ownership: .unknown, isActive: false, hasInternalBattery: false),
          message: ServiceError.shuttingDown.localizedDescription
        )
      }
      defer { updateSafetyTimer() }
      do {
        try action()
        return makeReply(success: true)
      } catch {
        return makeReply(success: false, message: error.localizedDescription)
      }
    }
    reply(HelperCodec.encode(response))
  }

  private func makeReply(success: Bool, message: String? = nil) -> HelperReply {
    let battery = power.battery()
    let setting = stateLoaded ? sleepSetting : .unknown
    let ownsSetting = session != nil && !sleepRestoredForPendingStop
    let remaining: TimeInterval?
    let batteryFloor: Int?
    if case .active(let record) = session, ownsSetting {
      remaining = SessionPolicy.remainingSeconds(for: record, bootSeconds: bootSeconds())
      batteryFloor = record.batteryFloor
    } else {
      remaining = nil
      batteryFloor = nil
    }

    let lastStopReason: String?
    switch lastStopEvent?.reason {
    case .startFailed: lastStopReason = "Could not start the session"
    case .helperShutdown: lastStopReason = "Helper stopped"
    default: lastStopReason = lastStopEvent?.reason.rawValue
    }

    return HelperReply(
      success: success,
      status: HelperStatus(
        ownership: SessionPolicy.ownership(sleepSetting: setting, hasManagedSession: ownsSetting),
        isActive: ownsSetting && setting != .enabled,
        hasInternalBattery: battery.hasInternalBattery,
        remainingSeconds: remaining,
        endDate: remaining.map { Date().addingTimeInterval($0) },
        batteryPercent: battery.percent,
        batteryFloor: batteryFloor,
        lastStopReason: lastStopReason,
        lastStopBatteryFloor: lastStopEvent?.batteryFloor,
        temperatureCelsius: lastTemperatureCelsius
      ),
      message: message
    )
  }

  private static func currentBootSessionIdentifier() -> String? {
    var value = [CChar](repeating: 0, count: 64)
    var size = value.count
    guard sysctlbyname("kern.bootsessionuuid", &value, &size, nil, 0) == 0,
      size > 1, size <= value.count, value[size - 1] == 0
    else { return nil }
    return String(decoding: value.prefix(size - 1).map(UInt8.init(bitPattern:)), as: UTF8.self)
  }
}

private enum ServiceError: LocalizedError {
  case preparedForRemoval
  case shuttingDown
  case sessionExists
  case externalSleepSetting
  case noBattery
  case batteryUnavailable
  case batteryAtFloor
  case tooHot
  case bootIdentifierUnavailable
  case stopSessionFirst
  case restoreBeforeRemoval

  var errorDescription: String? {
    switch self {
    case .preparedForRemoval: "The helper is ready for removal."
    case .shuttingDown: "The helper is shutting down."
    case .sessionExists: "The helper already has a session."
    case .externalSleepSetting: "Another app or command turned off sleep on your Mac."
    case .noBattery: "Liddddd needs a MacBook. This Mac has no battery."
    case .batteryUnavailable: "Liddddd could not check your battery level."
    case .batteryAtFloor: "Your battery is at or below the stop level."
    case .tooHot: "Your Mac is too hot to start Liddddd."
    case .bootIdentifierUnavailable: "The helper could not identify when your Mac started."
    case .stopSessionFirst: "Turn off Liddddd first."
    case .restoreBeforeRemoval: "Restore sleep on your Mac before removing the helper."
    }
  }
}
