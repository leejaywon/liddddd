import Darwin
import Foundation
import LidddddCore

final class ListenerDelegate: NSObject, NSXPCListenerDelegate {
  private let service: HelperService

  init(service: HelperService) {
    self.service = service
  }

  func listener(
    _ listener: NSXPCListener,
    shouldAcceptNewConnection connection: NSXPCConnection
  ) -> Bool {
    connection.setCodeSigningRequirement(
      LidddddConstants.codeSigningRequirement(for: LidddddConstants.appBundleIdentifier)
    )
    connection.exportedInterface = NSXPCInterface(with: LidddddHelperProtocol.self)
    connection.exportedObject = service
    connection.activate()
    return true
  }
}

signal(SIGTERM, SIG_IGN)
let service = HelperService()
let signalQueue = DispatchQueue.global(qos: .userInitiated)
let terminationSignal = DispatchSource.makeSignalSource(signal: SIGTERM, queue: signalQueue)
terminationSignal.setEventHandler {
  // A start with rollback can hold the lock for five commands (11.25 seconds).
  // Allow two more commands to restore and verify before the 25-second launchd timeout.
  let deadline = DispatchTime.now() + .seconds(19)
  signalQueue.asyncAfter(deadline: deadline + .seconds(1)) { exit(EXIT_FAILURE) }
  exit(service.stopForShutdown(deadline: deadline) ? EXIT_SUCCESS : EXIT_FAILURE)
}
terminationSignal.activate()

service.checkSafety()
let delegate = ListenerDelegate(service: service)
let listener = NSXPCListener(machServiceName: LidddddConstants.helperIdentifier)
listener.delegate = delegate
listener.activate()
RunLoop.current.run()
