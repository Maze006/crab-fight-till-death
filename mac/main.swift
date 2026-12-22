// The Mac app: a see-through window over the whole screen that lets every
// click through, a red stop button, and a crab in the menu bar. The fight, the
// brains and the drawing are the same code as on Windows, in the crab library.
import AppKit
import IOKit.ps

func text(_ what: String) -> String {
    var room = [CChar](repeating: 0, count: 512)
    crab_text(what, &room, Int32(room.count))
    return String(cString: room)
}

func fail(_ what: String) -> Never {
    let alert = NSAlert()
    alert.messageText = "Crab Fight could not go on"
    alert.informativeText = what
    alert.runModal()
    exit(1)
}

// "hf.co/someone/Name-GGUF:Q4" is a mouthful; the last part tells them apart.
func shortName(_ model: String) -> String { String(model.split(separator: "/").last ?? "") }

final class StopView: NSView {
    var stop: () -> Void = {}
    private var isHot = false { didSet { needsDisplay = true } }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) {} // kept, so that the mouseUp comes here too
    override func mouseUp(with event: NSEvent) { if bounds.contains(convert(event.locationInWindow, from: nil)) { stop() } }
    override func mouseEntered(with event: NSEvent) { isHot = true }
    override func mouseExited(with event: NSEvent) { isHot = false }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways], owner: self))
    }

    override func draw(_ dirtyRect: NSRect) {
        let color = isHot ? NSColor(red: 0.94, green: 0.24, blue: 0.2, alpha: 1) : NSColor(red: 0.82, green: 0.13, blue: 0.13, alpha: 1)
        let shape = NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 8, yRadius: 8)
        color.setFill()
        shape.fill()
        NSColor.white.setStroke()
        shape.lineWidth = 2
        shape.stroke()
        let side = bounds.height / 3
        NSColor.white.setFill()
        NSRect(x: side, y: side, width: side, height: side).fill()
        let words = NSAttributedString(string: "STOP", attributes: [.font: NSFont.boldSystemFont(ofSize: 14), .foregroundColor: NSColor.white])
        words.draw(at: NSPoint(x: side * 2 + 9, y: (bounds.height - words.size().height) / 2))
    }

    override func isAccessibilityElement() -> Bool { true }
    override func accessibilityRole() -> NSAccessibility.Role? { .button }
    override func accessibilityLabel() -> String? { "Stop Crab Fight" }
    override func accessibilityPerformPress() -> Bool { stop(); return true }
}

final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let home: URL
    let picture = CALayer()
    let menu = NSMenu()
    let score = NSMenuItem(), practice = NSMenuItem(), trainer = NSMenuItem()
    let trainers = NSMenu()
    var window: NSWindow!
    var stopWindow: NSPanel!
    var status: NSStatusItem!
    var timer: Timer?
    var lastFrame = CACurrentMediaTime(), lastLook = 0.0
    var wide = 0, tall = 0, frames = 0
    var isPaused = false

    init(home: URL) { self.home = home }

    func applicationDidFinishLaunching(_ note: Notification) {
        prepareHome()
        guard crab_open(home.path, 5) == 1 else { fail(text("trouble")) }
        buildWindow()
        buildStop()
        fit()
        buildMenu()
        NotificationCenter.default.addObserver(self, selector: #selector(fit), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        let clock = Timer(timeInterval: 1.0 / 60, repeats: true) { [unowned self] _ in self.frame() }
        RunLoop.main.add(clock, forMode: .common) // so that the fight goes on while the menu is open
        timer = clock
    }

    func applicationWillTerminate(_ note: Notification) {
        timer?.invalidate()
        window.orderOut(nil)
        stopWindow.orderOut(nil)
        crab_close()
    }

    // Reads the lesson count from a brain file header, or -1 if unreadable.
    func lessonsIn(_ url: URL) -> Int32 {
        guard let fh = try? FileHandle(forReadingFrom: url),
              let data = try? fh.read(upToCount: 12),
              data.count == 12 else { return -1 }
        func int32LE(_ o: Int) -> Int32 {
            return Int32(data[o]) | (Int32(data[o + 1]) << 8) | (Int32(data[o + 2]) << 16) | (Int32(data[o + 3]) << 24)
        }
        let magic = int32LE(0)
        return (magic == 0x43524233 || magic == 0x43524234 || magic == 0x43524235) ? int32LE(8) : -1
    }

    // The trained brains come with the app; upgrade local brains if the bundled ones have more lessons,
    // otherwise keep what the crabs have already learned here.
    func prepareHome() {
        let brains = home.appendingPathComponent("fighters.dat")
        do {
            try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
            if let starter = Bundle.main.url(forResource: "starter", withExtension: "dat") {
                let have = FileManager.default.fileExists(atPath: brains.path) ? lessonsIn(brains) : -1
                if have < lessonsIn(starter) {
                    if FileManager.default.fileExists(atPath: brains.path) {
                        try FileManager.default.removeItem(at: brains)
                    }
                    try FileManager.default.copyItem(at: starter, to: brains)
                }
            }
        } catch { fail(error.localizedDescription) }
    }

    func buildWindow() {
        window = NSWindow(contentRect: .zero, styleMask: .borderless, backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.ignoresMouseEvents = true
        window.isReleasedWhenClosed = false
        // On every desktop, but not over full-screen apps.
        window.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        let view = NSView()
        view.layer = picture
        view.wantsLayer = true
        picture.magnificationFilter = .nearest
        picture.contentsGravity = .resize
        window.contentView = view
    }

    func buildStop() {
        stopWindow = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 96, height: 36), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        stopWindow.isOpaque = false
        stopWindow.backgroundColor = .clear
        stopWindow.level = .screenSaver
        stopWindow.hidesOnDeactivate = false
        stopWindow.isReleasedWhenClosed = false
        stopWindow.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        let view = StopView()
        view.stop = { NSApp.terminate(nil) }
        stopWindow.contentView = view
    }

    // Makes everything the size of the main screen.
    @objc func fit() {
        guard let screen = NSScreen.screens.first else { return }
        window.setFrame(screen.frame, display: true)
        stopWindow.setFrameOrigin(NSPoint(x: screen.visibleFrame.maxX - 96 - 14, y: screen.visibleFrame.maxY - 36 - 12))
        wide = Int(screen.frame.width)
        tall = Int(screen.frame.height)
        guard crab_size(Int32(wide), Int32(tall)) == 1 else { fail(text("trouble")) }
        place()
    }

    func place() {
        let onDesktop = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
        window.level = crab_number("ontop") != 0 ? .statusBar : onDesktop
        window.orderFrontRegardless()
        stopWindow.orderFrontRegardless()
    }

    func frame() {
        let now = CACurrentMediaTime()
        if now - lastLook > 0.5 { lastLook = now; look() }
        let passed = now - lastFrame
        lastFrame = now
        guard !isPaused, window.occlusionState.contains(.visible), let pixels = crab_frame(passed) else { return }
        frames += 1
        let size = wide * tall * 4
        guard let data = CFDataCreate(nil, UnsafeRawPointer(pixels).assumingMemoryBound(to: UInt8.self), size),
              let source = CGDataProvider(data: data), let space = CGColorSpace(name: CGColorSpace.sRGB) else { return }
        let order = CGBitmapInfo(rawValue: CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.premultipliedFirst.rawValue)
        let image = CGImage(width: wide, height: tall, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: wide * 4, space: space,
                            bitmapInfo: order, provider: source, decode: nil, shouldInterpolate: false, intent: .defaultIntent)
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        picture.contents = image
        CATransaction.commit()
    }

    var isOnBattery: Bool {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let source = IOPSGetProvidingPowerSourceType(info)?.takeUnretainedValue() else { return false }
        return (source as String) == "Battery Power"
    }

    // Twice a second: whether practice should rest.
    func look() {
        let isHidden = !window.occlusionState.contains(.visible)
        crab_hold(isPaused || isHidden ? 1 : 0, isOnBattery ? 1 : 0)
    }

    // ---- the menu ---------------------------------------------------------------

    func buildMenu() {
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        status.button?.image = App.crab(18)
        status.button?.toolTip = "Crab Fight"
        menu.delegate = self
        menu.autoenablesItems = false
        for item in [score, practice, trainer] {
            item.isEnabled = false
            menu.addItem(item)
        }
        menu.addItem(.separator())
        add("Pause", #selector(pause), 1)
        add("New Round", #selector(newRound), 0)
        let sizes = NSMenu()
        for (name, size) in [("Small", 3), ("Medium", 5), ("Large", 7)] {
            let item = NSMenuItem(title: name, action: #selector(resize(_:)), keyEquivalent: "")
            item.target = self
            item.tag = size
            sizes.addItem(item)
        }
        add("Size", nil, 2).submenu = sizes
        add("In Front of My Windows", #selector(toggleTop), 3)
        add("Keep Learning", #selector(toggleLearning), 4)
        add("Trainer Model", nil, 5).submenu = trainers
        menu.addItem(.separator())
        add("Stop", #selector(stop), 6)
        list([], "Looking for local models...")
        status.menu = menu
    }

    @discardableResult
    func add(_ title: String, _ action: Selector?, _ tag: Int) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
        item.target = self
        item.tag = tag
        menu.addItem(item)
        return item
    }

    func menuWillOpen(_ opened: NSMenu) {
        score.title = text("score")
        practice.title = text("practice")
        trainer.title = text("trainer")
        menu.item(withTag: 1)?.state = isPaused ? .on : .off
        menu.item(withTag: 3)?.state = crab_number("ontop") != 0 ? .on : .off
        menu.item(withTag: 4)?.state = crab_number("learn") != 0 ? .on : .off
        menu.item(withTag: 2)?.submenu?.items.forEach { $0.state = Double($0.tag) == crab_number("size") ? .on : .off }
        // Asks Ollama what it has, without keeping the menu waiting for the answer.
        DispatchQueue.global().async {
            var room = [CChar](repeating: 0, count: 16384)
            let hasAnswered = crab_models(&room, Int32(room.count)) == 1
            let models = String(cString: room).split(separator: "\n").map(String.init)
            RunLoop.main.perform(inModes: [.common]) {
                self.list(models, hasAnswered ? "No local models found" : "Ollama is not answering: open it, then look again")
            }
        }
    }

    func list(_ models: [String], _ otherwise: String) {
        trainers.removeAllItems()
        trainers.autoenablesItems = false
        if models.isEmpty {
            let item = NSMenuItem(title: otherwise, action: nil, keyEquivalent: "")
            item.isEnabled = false
            trainers.addItem(item)
        }
        for model in models { addTrainer(shortName(model), model) }
        trainers.addItem(.separator())
        addTrainer("None (Practise Alone)", "")
    }

    func addTrainer(_ title: String, _ model: String) {
        let item = NSMenuItem(title: title, action: #selector(choose(_:)), keyEquivalent: "")
        item.target = self
        item.representedObject = model
        item.state = text("model") == model ? .on : .off
        trainers.addItem(item)
    }

    @objc func pause() { isPaused.toggle(); look() }
    @objc func newRound() { crab_new_round() }
    @objc func stop() { NSApp.terminate(nil) }
    @objc func toggleTop() { crab_set("ontop", crab_number("ontop") != 0 ? 0 : 1, nil); place() }
    @objc func toggleLearning() { crab_set("learn", crab_number("learn") != 0 ? 0 : 1, nil) }
    @objc func resize(_ item: NSMenuItem) { crab_set("size", Double(item.tag), nil); fit() }
    @objc func choose(_ item: NSMenuItem) { crab_set("trainer", 0, item.representedObject as? String ?? "") }

    static let art = ["...OOOOOOOOOO...", "...OOEOOOOEOO...", ".OOOOEOOOOEOOOO.", ".OOOOOOOOOOOOOO.", "...OOOOOOOOOO...", "...D.D....D.D...", "...D.D....D.D..."]
    static let paint: [Character: NSColor] = [
        "O": NSColor(red: 0.85, green: 0.47, blue: 0.34, alpha: 1), "D": NSColor(red: 0.72, green: 0.36, blue: 0.25, alpha: 1), "E": .black,
    ]

    static func crab(_ size: CGFloat) -> NSImage {
        NSImage(size: NSSize(width: size, height: size), flipped: true) { _ in
            let dot = size / 16
            for (row, line) in art.enumerated() {
                for (column, ink) in line.enumerated() {
                    guard let color = paint[ink] else { continue }
                    color.setFill()
                    NSRect(x: CGFloat(column) * dot, y: CGFloat(row) * dot * 1.4 + dot * 3, width: dot, height: dot * 1.4).fill()
                }
            }
            return true
        }
    }
}

func savePicture(_ image: NSBitmapImageRep, _ path: String) {
    try? image.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path))
}

// --icon SIZE FILE draws the app's icon, for build.sh.
func saveIcon(_ size: Int, _ path: String) {
    let image = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true,
                                 isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: image)
    let edge = CGFloat(size), full = NSRect(x: 0, y: 0, width: edge, height: edge)
    NSColor(red: 0.15, green: 0.17, blue: 0.21, alpha: 1).setFill()
    NSBezierPath(roundedRect: full.insetBy(dx: edge * 0.08, dy: edge * 0.08), xRadius: edge * 0.18, yRadius: edge * 0.18).fill()
    App.crab(edge).draw(in: full.insetBy(dx: edge * 0.18, dy: edge * 0.18))
    savePicture(image, path)
}

let arguments = CommandLine.arguments
func argument(after name: String) -> String? {
    guard let at = arguments.firstIndex(of: name), at + 1 < arguments.count else { return nil }
    return arguments[at + 1]
}

if let size = argument(after: "--icon").flatMap({ Int($0) }), let path = arguments.last {
    saveIcon(size, path)
    exit(0)
}
if let bundle = Bundle.main.bundleIdentifier, NSRunningApplication.runningApplications(withBundleIdentifier: bundle).count > 1 {
    exit(0) // already fighting
}

// --home FOLDER keeps what is learned somewhere else, for the check in check.swift.
let support = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Crab Fight")
let crabs = App(home: argument(after: "--home").map { URL(fileURLWithPath: $0) } ?? support)
NSApplication.shared.delegate = crabs
NSApplication.shared.setActivationPolicy(.accessory)
if let folder = argument(after: "--check") { check(crabs, into: folder) }
NSApplication.shared.run()
