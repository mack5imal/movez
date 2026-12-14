import Foundation
import XCTest
@testable import movez

/// The exact state behind every snapshot surface, for the Windows port to rebuild and compare
/// (DECISIONS 91): `Fixtures/screen-states.json` holds, keyed by `SnapshotSurface.rawValue`, the
/// surface's logical size and the value its renderer draws from.
///
/// The value is what `SnapshotRenderer` hands the surface's view: the `OverlayState` or
/// `StrengthOverlayState` for an overlay; the snapshot wrapper's inputs (the `PanelViewModel` and
/// its placement, the `MenuBarState` and whether a notice is pending) for a panel or the menu; the
/// `SettingsViewModel` or `NoticeViewModel` for a window; and the view's own inputs for the mode
/// sheets and the gallery, which have no state but the view.
@MainActor
final class WindowsReferenceScreenStates: XCTestCase {
    static let fixtureName = "screen-states.json"

    private let dump = ReferenceDump(dateStyle: .iso8601)

    func testScreenStatesMatchTheRecordedFixture() throws {
        XCTAssertEqual(TimeZone.current.secondsFromGMT(for: SnapshotFixtures.panelInstant), 0,
                       "the test scheme runs in \(ReferenceFixture.timeZone); see project.yml")
        let surfaces = SnapshotSurface.allCases
        XCTAssertEqual(surfaces.count, 66)

        let entries = surfaces.map { surface -> (key: String, value: ReferenceJSON) in
            (surface.rawValue, .object([
                ("surface", .string(surface.rawValue)),
                ("family", .string(String(describing: surface.family))),
                ("logicalSize", .object([
                    ("w", dump.json(Double(surface.size.width))),
                    ("h", dump.json(Double(surface.size.height)))
                ])),
                ("state", state(for: surface))
            ]))
        }
        let fixture: ReferenceJSON = .object([
            ("format", Self.format),
            ("surfaces", .object(entries.sorted { ReferenceJSON.utf8Less($0.key, $1.key) }))
        ])
        try ReferenceFixture.check(fixture, named: Self.fixtureName)
    }

    /// Nothing a surface draws from is written as opaque except closures, clocks' owners and the
    /// handful of framework objects a view model holds; a property wrapper left unwrapped would
    /// hide the surface's real state.
    func testNoSurfaceStateHidesBehindAPropertyWrapper() {
        for surface in SnapshotSurface.allCases {
            let text = state(for: surface).compactText
            XCTAssertFalse(text.contains("<opaque:Published"), surface.rawValue)
            XCTAssertFalse(text.contains("<opaque:State<"), surface.rawValue)
            XCTAssertFalse(text.contains("\"/Users/"), "\(surface.rawValue) holds a machine path")
        }
    }

    // MARK: - What each surface is drawn from

    func state(for surface: SnapshotSurface) -> ReferenceJSON {
        switch surface.family {
        case .gallery: return dump.inputs(of: GalleryView())
        case .overlay: return dump.json(overlayState(surface) as Any)
        case .strengthOverlay: return dump.json(strengthOverlayState(surface) as Any)
        case .panel, .micro, .strengthPanel: return panelInputs(surface)
        case .menu: return menuInputs(surface)
        case .modeSheet: return modeSheetInputs(surface)
        case .settings: return dump.json(settingsViewModel(surface) as Any)
        case .notice: return dump.json(noticeViewModel(surface) as Any)
        }
    }

    private func overlayState(_ surface: SnapshotSurface) -> OverlayState? {
        switch surface {
        case .overlayFull: return SnapshotFixtures.overlayRunning()
        case .overlayLeadIn: return SnapshotFixtures.overlayLeadIn()
        case .overlayPaused: return SnapshotFixtures.overlayPaused()
        case .overlaySide: return SnapshotFixtures.overlaySide()
        case .overlayLongName: return SnapshotFixtures.overlayLongName()
        default: return nil
        }
    }

    private func strengthOverlayState(_ surface: SnapshotSurface) -> StrengthOverlayState? {
        let table: [SnapshotSurface: () -> StrengthOverlayState] = [
            .overlayStrengthSet: SnapshotFixtures.strengthSet,
            .overlayStrengthWarmUp: SnapshotFixtures.strengthWarmUp,
            .overlayStrengthLeadIn: SnapshotFixtures.strengthLeadIn,
            .overlayStrengthRest: SnapshotFixtures.strengthRest,
            .overlayStrengthCoolDown: SnapshotFixtures.strengthCoolDown,
            .overlayStrengthSide: SnapshotFixtures.strengthSide,
            .overlayStrengthHold: SnapshotFixtures.strengthHold,
            .overlayStrengthPaused: SnapshotFixtures.strengthPaused,
            .overlayStrengthReducedMotion: SnapshotFixtures.strengthReducedMotion,
            .overlayStrengthLongDose: SnapshotFixtures.strengthLongDose,
            .overlayStrengthRelaxed: SnapshotFixtures.strengthRelaxed,
            .overlayEndRange: SnapshotFixtures.endRange,
            .overlayEndRangeLeadIn: SnapshotFixtures.endRangeLeadIn,
            .overlayEndRangeSide: SnapshotFixtures.endRangeSide,
            .overlayEndRangePaused: SnapshotFixtures.endRangePaused
        ]
        return table[surface]?()
    }

    private func panelInputs(_ surface: SnapshotSurface) -> ReferenceJSON {
        guard let model = panelViewModel(surface) else { return .null }
        let placement: PanelSnapshot.Placement = surface == .toast ? .topRight : .topCentre
        return dump.inputs(of: PanelSnapshot(viewModel: model, placement: placement))
    }

    private func panelViewModel(_ surface: SnapshotSurface) -> PanelViewModel? {
        let fixtures = SnapshotFixtures.self
        switch surface {
        case .headsUp: return fixtures.headsUp()
        case .headsUpDeferred: return fixtures.headsUp(deferred: true)
        case .toast: return fixtures.awayToast()
        case .microCountIn: return fixtures.microCountIn()
        case .microFirstLeadIn: return fixtures.microRunning(elapsed: fixtures.microFirstLeadInElapsed)
        case .microRunning: return fixtures.microRunning()
        case .microLeadIn: return fixtures.microRunning(elapsed: fixtures.microLeadInElapsed)
        case .microSecond: return fixtures.microRunning(elapsed: fixtures.microSecondElapsed)
        case .microSide:
            return fixtures.microRunning(elapsed: fixtures.microSideElapsed, micro: MicroPanelBreak(fixtures.microSideBreak()))
        default: return strengthPanelViewModel(surface)
        }
    }

    private func strengthPanelViewModel(_ surface: SnapshotSurface) -> PanelViewModel? {
        let fixtures = SnapshotFixtures.self
        switch surface {
        case .headsUpStrength: return fixtures.strengthHeadsUp()
        case .headsUpStrengthEndRange: return fixtures.strengthHeadsUp(announced: .endRange)
        case .headsUpStrengthDeferred: return fixtures.strengthHeadsUp(deferred: true)
        case .microStrengthCountIn: return fixtures.strengthMicroCountIn()
        case .microStrengthLeadIn: return fixtures.strengthMicroRunning(elapsed: fixtures.microFirstLeadInElapsed)
        case .microStrengthRunning: return fixtures.strengthMicroRunning()
        case .microStrengthSide: return fixtures.strengthMicroRunning(elapsed: fixtures.microSideElapsed, perSide: true)
        case .microStrengthSecond: return fixtures.strengthMicroRunning(elapsed: fixtures.microLeadInElapsed)
        case .microStrengthLongText: return fixtures.strengthMicroLongText()
        default: return nil
        }
    }

    private func menuInputs(_ surface: SnapshotSurface) -> ReferenceJSON {
        let fixtures = SnapshotFixtures.self
        let state: MenuBarState?
        switch surface {
        case .menuSitting: state = fixtures.menuSitting()
        case .menuPaused: state = fixtures.menuPaused()
        case .menuOffHours, .menuNotice: state = fixtures.menuOffHours()
        case .menuAway: state = fixtures.menuAway()
        case .menuStrength: state = fixtures.menuStrength()
        case .menuStrengthPaused: state = fixtures.menuStrengthPaused()
        case .menuStrengthOffHours: state = fixtures.menuStrengthOffHours()
        case .menuStrengthAway: state = fixtures.menuStrengthAway()
        default: state = nil
        }
        guard let state else { return .null }
        return dump.inputs(of: MenuSnapshot(state: state, pendingNotice: surface == .menuNotice))
    }

    private func modeSheetInputs(_ surface: SnapshotSurface) -> ReferenceJSON {
        switch surface {
        case .menuIcon: return dump.inputs(of: MenuIconStrip())
        case .menuIconStrength: return dump.inputs(of: MenuIconStrip(definition: SnapshotFixtures.strengthMode))
        case .menuIcons: return dump.inputs(of: MenuIconSheet(mode: .sitting))
        case .menuIconsPaused: return dump.inputs(of: MenuIconSheet(mode: .paused))
        case .menuIconsOffHours: return dump.inputs(of: MenuIconSheet(mode: .offHours))
        case .modeBadges: return dump.inputs(of: ModeBadgeSheet())
        default: return .null
        }
    }

    private func settingsViewModel(_ surface: SnapshotSurface) -> SettingsViewModel? {
        let fixtures = SnapshotFixtures.self
        switch surface {
        case .settings: return fixtures.settingsViewModel()
        case .settingsHours: return fixtures.settingsViewModel(sheet: .workingHours)
        case .settingsLibrary: return fixtures.settingsViewModel(sheet: .library, search: "hip")
        case .settingsExceptions: return fixtures.settingsViewModel(sheet: .exceptions)
        case .settingsCustom: return fixtures.settingsViewModel(preset: .custom)
        case .settingsStrength: return fixtures.strengthSettingsViewModel()
        case .settingsStrengthLibrary: return fixtures.strengthSettingsViewModel(sheet: .modeLibrary)
        case .settingsStrengthSetup: return fixtures.strengthSetupViewModel()
        case .debug: return fixtures.debugSettingsViewModel()
        default: return nil
        }
    }

    private func noticeViewModel(_ surface: SnapshotSurface) -> NoticeViewModel? {
        switch surface {
        case .notice: return SnapshotFixtures.noticeViewModel(mode: .accept)
        case .noticeEnd: return SnapshotFixtures.noticeViewModel(mode: .accept, reachedEnd: true)
        case .noticeRead: return SnapshotFixtures.noticeViewModel(mode: .read)
        default: return nil
        }
    }

    static var format: ReferenceJSON {
        .object([
            ("fixture", .string("The state behind every snapshot surface, recorded by the Mac app (DECISIONS 91); "
                + "Windows rebuilds and compares it")),
            ("record", .string("TEST_RUNNER_MOVEZ_RECORD_WINDOWS=1 xcodebuild … test "
                + "-only-testing:movezTests/WindowsReferenceScreenStates")),
            ("timeZone", .string(ReferenceFixture.timeZone)),
            ("surfaces", .string("keyed by SnapshotSurface.rawValue: {surface, family, logicalSize: {w, h} in points, state}")),
            ("state", .string("overlay: OverlayState / StrengthOverlayState; panel, micro, strengthPanel: PanelSnapshot's inputs; "
                + "menu: MenuSnapshot's inputs; modeSheet and gallery: the view's inputs; settings: SettingsViewModel; "
                + "notice: NoticeViewModel; null where the bundled library or notice did not load")),
            ("encoding", ReferenceDump.formatDescription)
        ])
    }
}
