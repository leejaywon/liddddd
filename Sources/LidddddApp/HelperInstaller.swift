import Foundation
import LidddddCore
import ServiceManagement

enum HelperAvailability {
  case wrongLocation
  case ready
  case approvalRequired
  case repairRequired
  case unavailable(String)
}

@MainActor
final class HelperInstaller {
  private let service = SMAppService.daemon(plistName: LidddddConstants.helperPlistName)
  private var registrationError: String?
  private var wasEnabled = false

  var isEnabled: Bool { service.status == .enabled }

  var isRegistered: Bool {
    switch service.status {
    case .notRegistered, .notFound: false
    case .enabled, .requiresApproval: true
    @unknown default: true
    }
  }

  func ensureRegistered() -> HelperAvailability {
    guard isRunningFromApplications else { return .wrongLocation }
    switch service.status {
    case .notRegistered, .notFound:
      if hasHelperPayload {
        do { try register() } catch {}
      }
    default:
      break
    }
    return currentAvailability()
  }

  func currentAvailability() -> HelperAvailability {
    guard isRunningFromApplications else { return .wrongLocation }
    let status = service.status
    switch status {
    case .enabled:
      wasEnabled = true
      registrationError = nil
      return .ready
    case .requiresApproval:
      registrationError = nil
      return .approvalRequired
    case .notRegistered, .notFound:
      if let registrationError { return .unavailable(registrationError) }
      if wasEnabled { return .repairRequired }
      if !hasHelperPayload || status == .notFound {
        return .unavailable("This copy of Liddddd is missing its helper.")
      }
      return .unavailable("The helper is not set up.")
    @unknown default:
      return .unavailable("Liddddd could not check its helper.")
    }
  }

  func repairHelper(replacingRegisteredHelper: Bool) async throws {
    guard replacingRegisteredHelper else { return try register() }
    try await uninstallHelper()
    // macOS can refuse to register a helper just after it was unregistered.
    for _ in 1...3 {
      do { return try register() } catch where !isRegistered {
        try await Task.sleep(for: .seconds(1))
      }
    }
    try register()
  }

  func uninstallHelper() async throws {
    if isRegistered {
      // The async overload sends the non-Sendable service off the main actor,
      // which Swift 6.0 and 6.1 reject, so use the completion-handler form.
      try await withCheckedThrowingContinuation {
        (continuation: CheckedContinuation<Void, Error>) in
        service.unregister { @Sendable error in
          if let error {
            continuation.resume(throwing: error)
          } else {
            continuation.resume()
          }
        }
      }
    }
    registrationError = nil
  }

  func openApprovalSettings() {
    SMAppService.openSystemSettingsLoginItems()
  }

  private func register() throws {
    do {
      try service.register()
      registrationError = nil
    } catch {
      registrationError = "The helper could not be set up: \(error.localizedDescription)"
      throw error
    }
  }

  private var isRunningFromApplications: Bool {
    Bundle.main.bundleURL.standardizedFileURL.path == "/Applications/Liddddd.app"
  }

  private var hasHelperPayload: Bool {
    let library = Bundle.main.bundleURL.appendingPathComponent("Contents/Library")
    let plist = library.appendingPathComponent("LaunchDaemons/\(LidddddConstants.helperPlistName)")
    let executable = library.appendingPathComponent("LaunchServices/LidddddHelper")
    return FileManager.default.fileExists(atPath: plist.path)
      && FileManager.default.isExecutableFile(atPath: executable.path)
  }
}
