import Darwin
import Foundation

public enum BootClock {
  public static var seconds: TimeInterval {
    // This Darwin clock includes time spent asleep.
    TimeInterval(clock_gettime_nsec_np(CLOCK_MONOTONIC)) / 1_000_000_000
  }
}
