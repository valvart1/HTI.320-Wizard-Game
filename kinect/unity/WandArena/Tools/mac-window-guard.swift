// Watches the windows of one process (a windowed Mac player started by Tools/mac-run.sh --window) and stops the
// process at once if one of its windows reaches into the left part of the main screen, so a test run never hides
// what is shown there (the terminal, a sidebar). It prints every change of the window's frame (in points, origin at
// the top left of the main screen), so the log shows where the player put its window. INTEGRATOR tool; no
// permission is needed (window bounds are public), and it never moves or touches the window itself.
//
// Usage: mac-window-guard screen                       print the main screen's frame in points and its scale
//        mac-window-guard <pid> <left fraction> [s]    watch <pid> for at most s seconds (default: until it ends);
//                                                      stop it (SIGKILL) if a window's left edge < fraction * width
// Build: swiftc -O -o <scratch>/mac-window-guard Tools/mac-window-guard.swift (mac-run.sh does it on first use).
import AppKit
import CoreGraphics
import Foundation

func mainScreen() -> (width: Double, height: Double, scale: Double) {
    let bounds = CGDisplayBounds(CGMainDisplayID())
    let scale = NSScreen.main?.backingScaleFactor ?? 1.0
    return (Double(bounds.width), Double(bounds.height), Double(scale))
}

let args = CommandLine.arguments
if args.count >= 2 && args[1] == "screen" {
    let s = mainScreen()
    print(String(format: "screen %.0f x %.0f points, scale %.1f", s.width, s.height, s.scale))
    exit(0)
}
guard args.count >= 3, let pid = Int32(args[1]), let fraction = Double(args[2]) else {
    FileHandle.standardError.write("usage: mac-window-guard screen | <pid> <left fraction> [seconds]\n".data(using: .utf8)!)
    exit(2)
}
let limitSeconds = args.count >= 4 ? Double(args[3]) ?? 0 : 0
let screen = mainScreen()
let minLeft = fraction * screen.width
let started = Date()
var last = ""
setvbuf(stdout, nil, _IOLBF, 0)
print(String(format: "guard: pid %d, screen %.0f x %.0f points (scale %.1f), windows must stay right of x = %.0f",
             pid, screen.width, screen.height, screen.scale, minLeft))

while kill(pid, 0) == 0 {
    if limitSeconds > 0 && Date().timeIntervalSince(started) > limitSeconds { break }
    let list = CGWindowListCopyWindowInfo([.optionAll], kCGNullWindowID) as? [[String: Any]] ?? []
    var frames: [String] = []
    for info in list {
        guard let owner = info[kCGWindowOwnerPID as String] as? Int32, owner == pid,
              let layer = info[kCGWindowLayer as String] as? Int, layer == 0,
              let bounds = info[kCGWindowBounds as String] as? [String: Double],
              let x = bounds["X"], let y = bounds["Y"], let w = bounds["Width"], let h = bounds["Height"],
              w > 40, h > 40 else { continue }
        let onScreen = (info[kCGWindowIsOnscreen as String] as? Bool) ?? false
        frames.append(String(format: "%.0f,%.0f %.0fx%.0f%@", x, y, w, h, onScreen ? "" : " (not on screen)"))
        if onScreen && x < minLeft && x + w > 0 {
            print(String(format: "guard: STOPPING pid %d: its window at x = %.0f reaches into the left %.0f points", pid, x, minLeft))
            kill(pid, SIGKILL)
            exit(3)
        }
    }
    let now = frames.joined(separator: "; ")
    if now != last {
        print(String(format: "guard: %.2f s window %@", Date().timeIntervalSince(started), now.isEmpty ? "none" : now))
        last = now
    }
    usleep(10_000)
}
exit(0)
