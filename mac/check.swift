// Run as "Crab Fight --check FOLDER": plays the fight for a while on a real
// screen, writes down how it went, presses the stop button, and so ends. It is
// how the app is tested on machines nobody sits at.
import AppKit

func check(_ app: App, into folder: String) {
    var lines: [String] = []
    var isGood = true
    func expect(_ what: String, _ isTrue: Bool) {
        lines.append((isTrue ? "pass  " : "FAIL  ") + what)
        if !isTrue { isGood = false }
    }
    func write() {
        try? lines.joined(separator: "\n").write(toFile: folder + "/check.txt", atomically: true, encoding: .utf8)
    }
    func painted(_ image: CGImage) -> Int {
        guard let data = image.dataProvider?.data, let bytes = CFDataGetBytePtr(data) else { return 0 }
        var count = 0
        for at in stride(from: 3, to: CFDataGetLength(data), by: 4) where bytes[at] > 0 { count += 1 }
        return count
    }
    func after(_ seconds: Double, _ work: @escaping () -> Void) {
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds, execute: work)
    }

    var framesBefore = 0
    var cpuBefore = clock()
    after(4) {
        framesBefore = app.frames
        cpuBefore = clock()
    }
    after(24) {
        let rate = Double(app.frames - framesBefore) / 20
        let cpu = Double(clock() - cpuBefore) / Double(CLOCKS_PER_SEC) / 20 / Double(ProcessInfo.processInfo.activeProcessorCount)
        let screen = NSScreen.screens[0]
        lines.append(String(format: "%.1f pictures a second, %.1f%% of the processor, screen %d by %d", rate, cpu * 100, app.wide, app.tall))
        expect("the fight moves", rate > 5)
        expect("the window covers the screen", app.window.frame == screen.frame)
        expect("clicks go through the crabs", app.window.ignoresMouseEvents)
        expect("the crabs are in front of other windows", app.window.level.rawValue > NSWindow.Level.floating.rawValue)
        expect("the stop button is on screen", app.stopWindow.isVisible && screen.visibleFrame.contains(app.stopWindow.frame))
        expect("the stop button is above the crabs", app.stopWindow.level.rawValue > app.window.level.rawValue)
        expect("the app does not take the keyboard", !NSApp.isActive)
        if let contents = app.picture.contents {
            let image = contents as! CGImage
            let count = painted(image)
            expect("crabs are painted, and most of the screen is left clear", count > 500 && count < image.width * image.height / 2)
            savePicture(NSBitmapImageRep(cgImage: image), folder + "/crabs.png")
        } else {
            expect("there is a picture", false)
        }
        if let view = app.stopWindow.contentView, let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) {
            view.cacheDisplay(in: view.bounds, to: image)
            savePicture(image, folder + "/stop.png")
        }
        app.menuWillOpen(app.menu)
        lines.append("menu: " + app.menu.items.map { $0.title }.joined(separator: " / "))
        expect("the menu has the score and the lessons", app.score.title.contains("Orange") && app.practice.title.contains("lessons"))
        app.resize(app.menu.item(withTag: 2)!.submenu!.items[2])
        expect("the size can be changed", crab_number("size") == 7)
        app.toggleTop()
        expect("the crabs can go behind the windows", app.window.level.rawValue < NSWindow.Level.normal.rawValue)
        app.toggleTop()
        app.choose(app.trainers.items.last!)
        expect("the trainer can be turned off", text("model") == "")
        app.pause()
        let still = app.frames
        after(1) {
            expect("a pause stops the picture", app.frames == still)
            app.pause()
            lines.append(isGood ? "all passed" : "something failed")
            write()
            // The last line is only there if the button does end the app.
            NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification, object: nil, queue: nil) { _ in
                lines.append("pass  the stop button ends the app")
                write()
            }
            after(5) { exit(2) }
            for kind in [NSEvent.EventType.leftMouseDown, .leftMouseUp] {
                let click = NSEvent.mouseEvent(with: kind, location: NSPoint(x: 40, y: 18), modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                                               windowNumber: app.stopWindow.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1)
                app.stopWindow.sendEvent(click!)
            }
        }
    }
}
