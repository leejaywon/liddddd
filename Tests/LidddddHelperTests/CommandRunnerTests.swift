import Foundation
import XCTest

@testable import LidddddHelper

final class CommandRunnerTests: XCTestCase {
  func testDrainsAndCapsBothPipes() throws {
    let result = try CommandRunner.run(
      "/bin/sh",
      arguments: ["-c", "/usr/bin/head -c 100000 /dev/zero; /usr/bin/head -c 100000 /dev/zero >&2"]
    )
    XCTAssertEqual(result.terminationStatus, 0)
    XCTAssertEqual(result.standardOutput.utf8.count, 64 * 1024)
    XCTAssertEqual(result.standardError.utf8.count, 64 * 1024)
    XCTAssertTrue(result.outputWasTruncated)
  }

  func testFixedEnvironment() throws {
    let result = try CommandRunner.run("/usr/bin/env", arguments: [])
    XCTAssertEqual(result.terminationStatus, 0)
    XCTAssertEqual(
      Set(result.standardOutput.split(separator: "\n")),
      ["PATH=/usr/bin:/bin:/usr/sbin:/sbin", "LC_ALL=C"]
    )
  }

  func testTimeoutReturnsWhenChildIgnoresTerminate() {
    let start = DispatchTime.now()
    XCTAssertThrowsError(
      try CommandRunner.run(
        "/bin/sh",
        arguments: ["-c", "trap '' TERM; while :; do :; done"],
        deadline: start + .milliseconds(200)
      )
    ) {
      guard case CommandError.timedOut = $0 else { return XCTFail("Unexpected error: \($0)") }
    }
    XCTAssertLessThan(DispatchTime.now().uptimeNanoseconds - start.uptimeNanoseconds, 2_000_000_000)
  }
}
