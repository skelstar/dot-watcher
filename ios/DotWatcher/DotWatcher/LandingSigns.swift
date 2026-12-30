import SwiftUI

// The start screen's "sign" buttons: Go, Join and Create, plus a placeholder event sign. Laid out
// like the Android app's, from the Navy and orange palette (Palette 2) in .ai/mockups/landing-signs.html.

/// The sign colours.
enum SignPalette {
    static let navy = Color(red: 0x1F / 255, green: 0x33 / 255, blue: 0x50 / 255)
    static let sand = Color(red: 0xF2 / 255, green: 0xEF / 255, blue: 0xE4 / 255)
    static let cream = Color(red: 0xF6 / 255, green: 0xF1 / 255, blue: 0xE4 / 255)
    static let orange = Color(red: 0xF2 / 255, green: 0x8C / 255, blue: 0x28 / 255)
    static let ink = Color(red: 0x1F / 255, green: 0x2A / 255, blue: 0x3D / 255)
}

/// Space Mono Regular (OFL, ios/third_party): every sign's label, title and subtitle; Bold is only for the Status
/// tile's "ready". Registered through
/// `UIAppFonts` in Info.plist. Monospaced, so a title's width depends only on how many characters it has
/// (see `FittedSignTitle`). Falls back to the system monospaced font if the file can't be loaded. The rest of
/// the app uses Red Hat Text (`AppFont`).
enum SignFont {
    static func font(size: CGFloat) -> Font {
        Font(uiFont(size: size))
    }

    /// The same font as `font(size:)`, for reading its metrics and measuring text.
    static func uiFont(size: CGFloat, bold: Bool = false) -> UIFont {
        guard let font = UIFont(name: bold ? "SpaceMono-Bold" : "SpaceMono-Regular", size: size) else {
            return UIFontMetrics.default.scaledFont(
                for: .monospacedSystemFont(ofSize: size, weight: bold ? .bold : .regular)
            )
        }
        return UIFontMetrics.default.scaledFont(for: font)
    }
}

private let signBarHeight: CGFloat = 12
private let signFrameWidth: CGFloat = 2
private let signLineSpacing: CGFloat = 3
private let signSubtitleSize: CGFloat = 13
/// The smallest a title shrinks to before it is cut with "…". See `FittedSignTitle`.
private let signTitleMinimumSize: CGFloat = 24

/// The line icon on the right of a sign. All are drawn with the same stroke so they read as a set:
/// chevrons to head off (Go, events), an arrow going in to join a run, a plus to make a new one.
enum SignIcon {
    /// `up` and `down` open and close the nearby tile, `right` leads off, `pin` marks it.
    case chevrons, enter, plus, up, down, right, pin

    /// Stroke width in the drawing's own units; the drawings are 56 units tall.
    fileprivate static let stroke: CGFloat = 6.5

    /// How much of the span from title to subtitle the icon fills. The chevrons are drawn smaller
    /// (0.8 x 0.8) so they don't outweigh the lettering, as in .ai/mockups/go-sign-icons.html.
    fileprivate var scale: CGFloat { self == .chevrons ? 0.64 : 0.8 }

    /// The drawing's box, in the units its paths use.
    fileprivate var box: CGSize {
        self == .chevrons ? CGSize(width: 40, height: 56) : CGSize(width: 56, height: 56)
    }

    /// The lines, inset by half the stroke so the ink fills the box exactly.
    fileprivate var path: Path {
        let s = Self.stroke / 2
        var path = Path()
        func line(_ points: CGPoint...) { path.addLines(points) }
        switch self {
        case .chevrons:
            line(CGPoint(x: s, y: s), CGPoint(x: s + 15, y: 28), CGPoint(x: s, y: 56 - s))
            line(CGPoint(x: s + 18, y: s), CGPoint(x: s + 33, y: 28), CGPoint(x: s + 18, y: 56 - s))
        case .enter:
            line(CGPoint(x: 31, y: s), CGPoint(x: 56 - s, y: s), CGPoint(x: 56 - s, y: 56 - s), CGPoint(x: 31, y: 56 - s))
            line(CGPoint(x: s, y: 28), CGPoint(x: 39, y: 28))
            line(CGPoint(x: 27.5, y: 16.5), CGPoint(x: 39, y: 28), CGPoint(x: 27.5, y: 39.5))
        case .plus:
            line(CGPoint(x: 28, y: s), CGPoint(x: 28, y: 56 - s))
            line(CGPoint(x: s, y: 28), CGPoint(x: 56 - s, y: 28))
        case .up:
            line(CGPoint(x: 10, y: 37), CGPoint(x: 28, y: 19), CGPoint(x: 46, y: 37))
        case .down:
            line(CGPoint(x: 10, y: 19), CGPoint(x: 28, y: 37), CGPoint(x: 46, y: 19))
        case .right:
            line(CGPoint(x: 19, y: 10), CGPoint(x: 37, y: 28), CGPoint(x: 19, y: 46))
        case .pin:
            path.move(to: CGPoint(x: 28, y: 52.5))
            path.addCurve(to: CGPoint(x: 9, y: 22), control1: CGPoint(x: 14, y: 38), control2: CGPoint(x: 9, y: 30))
            path.addArc(
                center: CGPoint(x: 28, y: 22), radius: 19, startAngle: .degrees(180), endAngle: .degrees(360),
                clockwise: false
            )
            path.addCurve(to: CGPoint(x: 28, y: 52.5), control1: CGPoint(x: 47, y: 30), control2: CGPoint(x: 42, y: 38))
            path.addEllipse(in: CGRect(x: 21.5, y: 15.5, width: 13, height: 13))
        }
        return path
    }
}

private struct SignGlyph: Shape {
    let icon: SignIcon

    func path(in rect: CGRect) -> Path {
        let scale = rect.height / icon.box.height
        return icon.path.applying(
            CGAffineTransform(scaleX: scale, y: scale).translatedBy(x: rect.minX / scale, y: rect.minY / scale)
        )
    }
}

/// Where a sign's icon goes: `SignIcon.scale` of the height from the top of the title's capitals to the
/// baseline of the line under it (or of the title, when there's no line under it), centred on that span. Worked out
/// from the fonts' metrics, from the top of the text.
private struct IconPlacement {
    let top: CGFloat
    let height: CGFloat

    init(icon: SignIcon, hasEyebrow: Bool, titleSize: CGFloat, hasSubtitle: Bool = true) {
        let titleFont = SignFont.uiFont(size: titleSize)
        let subtitleFont = SignFont.uiFont(size: signSubtitleSize)
        let titleTop = hasEyebrow ? SignFont.uiFont(size: 11).lineHeight + signLineSpacing : 0
        let capTop = titleTop + titleFont.ascender - titleFont.capHeight
        let subtitleBaseline = titleTop + titleFont.lineHeight + signLineSpacing + subtitleFont.ascender
        let span = (hasSubtitle ? subtitleBaseline : titleTop + titleFont.ascender) - capTop
        height = span * icon.scale
        top = capTop + (span - height) / 2
    }
}

/// Title and a smaller line under it on the left, an icon on the right.
private struct SignContent: View {
    var eyebrow: String?
    let title: String
    let subtitle: String
    let titleSize: CGFloat
    let icon: SignIcon
    let ink: Color
    /// Whether the icon nudges to the right now and then (Go only).
    var nudging = false
    /// When set, this dot goes in front of the title, and there is no line under it (nearby tiles).
    var organiser: OrganiserDot?
    /// False leaves the subtitle line out (a tile too short for it); VoiceOver still reads it from the sign's label.
    var showsSubtitle = true
    /// The most lines the subtitle may take, cut with "…" past that; nil lets it wrap.
    var subtitleLineLimit: Int? = nil

    var body: some View {
        let hasSubtitle = showsSubtitle && organiser == nil
        let placement = IconPlacement(
            icon: icon, hasEyebrow: eyebrow != nil, titleSize: titleSize, hasSubtitle: hasSubtitle
        )
        HStack(alignment: .top, spacing: 12) {
            VStack(alignment: .leading, spacing: signLineSpacing) {
                if let eyebrow {
                    Text(eyebrow.uppercased())
                        .font(SignFont.font(size: 11))
                        .tracking(1)
                }
                HStack(spacing: 8) {
                    if let organiser { organiser }
                    FittedSignTitle(title: title, size: titleSize)
                }
                if hasSubtitle {
                    Text(subtitle)
                        .font(SignFont.font(size: signSubtitleSize))
                        .lineLimit(subtitleLineLimit)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            SignGlyph(icon: icon)
                .stroke(style: StrokeStyle(
                    lineWidth: placement.height * SignIcon.stroke / icon.box.height,
                    lineCap: .round, lineJoin: .round
                ))
                .frame(width: placement.height * icon.box.width / icon.box.height, height: placement.height)
                .modifier(ArrowNudge(active: nudging))
                .padding(.top, placement.top)
                .accessibilityHidden(true)
        }
        .foregroundStyle(ink)
    }
}

/// A sign's title, shown lowercase, on one line. Only a title that won't fit changes: it steps down 2pt at a time
/// from its own size to `signTitleMinimumSize`, the last step 2% tighter, and if it still doesn't fit it is cut
/// with "…". `ViewThatFits` measures each candidate at the current text size, so Dynamic Type and the tile's
/// width are both taken into account. Go, Join and Create always fit at their own size. The spoken label is the
/// sign's (`accessibilityLabel`), so VoiceOver reads the title as written, not lowercased or cut.
private struct FittedSignTitle: View {
    let title: String
    let size: CGFloat
    /// The smallest it shrinks to; small tiles (Join and Create at 2x2) go below the usual minimum.
    var minimum: CGFloat = signTitleMinimumSize

    private var sizes: [CGFloat] {
        size <= minimum ? [size] : Array(stride(from: size, through: minimum, by: -2))
    }

    private func line(_ size: CGFloat) -> some View {
        Text(title.lowercased())
            .font(SignFont.font(size: size))
            .tracking(size == minimum ? -0.02 * SignFont.uiFont(size: size).pointSize : 0)
            .lineLimit(1)
    }

    var body: some View {
        ViewThatFits(in: .horizontal) {
            ForEach(sizes, id: \.self) { size in
                line(size).fixedSize(horizontal: true, vertical: false)
            }
            line(sizes.last ?? size).truncationMode(.tail)
        }
    }
}

/// Two quick 7pt pushes to the right, then a rest, every 3.5 seconds: a small "this way" on the Go
/// chevrons. Off while `active` is false (Go is held) and when Reduce Motion is on. Moves the drawing
/// only, so the sign's layout doesn't change.
private struct ArrowNudge: ViewModifier {
    let active: Bool
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private static let push: CGFloat = 7
    private static let step: TimeInterval = 0.21

    func body(content: Content) -> some View {
        if active && !reduceMotion {
            content.keyframeAnimator(initialValue: CGFloat(0), repeating: true) { view, x in
                view.offset(x: x)
            } keyframes: { _ in
                KeyframeTrack {
                    CubicKeyframe(Self.push, duration: Self.step)
                    CubicKeyframe(0, duration: Self.step)
                    CubicKeyframe(Self.push, duration: Self.step)
                    CubicKeyframe(0, duration: Self.step)
                    LinearKeyframe(0, duration: 3.5 - 4 * Self.step)
                }
            }
        } else {
            content
        }
    }
}

/// The cream sign (Join, Create) as a tile on the start screen's grid: 3x2 in the starting layout, so Join and
/// Create share a row. The icon sits in the top corner and the title and a short line run along the bottom, so
/// both fit half the screen's width. Fills whatever size the grid gives it.
struct SignTile: View {
    /// How much of the sign fits its tile: the icon alone (1x1), everything smaller (2x2), or the full sign (3x2
    /// and wider).
    enum Size {
        case iconOnly, small, regular
    }

    let title: String
    /// The short line under the title ("Invite code"); half the width has no room for the longer one.
    let subtitle: String
    /// What VoiceOver reads after the title, the longer line ("Enter an invite code").
    let spokenSubtitle: String
    let icon: SignIcon
    var size: Size = .regular
    let action: () -> Void

    private var iconHeight: CGFloat { size == .small ? 18 : 22 }

    var body: some View {
        let colors = SignColors.current
        Button(action: action) {
            Group {
                if size == .iconOnly {
                    glyph
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    VStack(alignment: .leading, spacing: 0) {
                        glyph
                            .frame(maxWidth: .infinity, alignment: .trailing)
                        Spacer(minLength: size == .small ? 4 : 6)
                        VStack(alignment: .leading, spacing: signLineSpacing) {
                            FittedSignTitle(
                                title: title, size: size == .small ? 20 : 26,
                                minimum: size == .small ? 14 : signTitleMinimumSize
                            )
                            Text(subtitle)
                                .font(SignFont.font(size: size == .small ? 11 : signSubtitleSize))
                                .lineLimit(1)
                                .minimumScaleFactor(size == .small ? 0.7 : 1)
                        }
                    }
                    .padding(.horizontal, size == .small ? 10 : 14)
                    .padding(.vertical, size == .small ? 8 : 10)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                }
            }
            .foregroundStyle(colors.altFg)
            .background(colors.altBg)
            // The frame only when the tile is too close to the screen to stand out, like the other tiles' edges.
            .signEdge(colors.edge(for: .alt), width: signFrameWidth)
            .contentShape(Rectangle())
        }
        .buttonStyle(.signTile(SignColors.current.altFg))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(title). \(spokenSubtitle)")
        .accessibilityAddTraits(.isButton)
    }

    private var glyph: some View {
        SignGlyph(icon: icon)
            .stroke(style: StrokeStyle(
                lineWidth: iconHeight * SignIcon.stroke / icon.box.height,
                lineCap: .round, lineJoin: .round
            ))
            .frame(width: iconHeight * icon.box.width / icon.box.height, height: iconHeight)
            .accessibilityHidden(true)
    }
}

/// The Go sign, with a sand bar across the top. Held rather than
/// tapped, like the round Go button was: a lighter fill sweeps across while it is pressed and
/// `onComplete` runs when full, so a pocket can't start tracking.
struct HoldSignButton: View {
    let title: String
    let subtitle: String
    /// A small line above the title.
    var eyebrow: String? = nil
    /// On the start screen's grid: fill the tile (6x3) instead of standing at its own 162pt minimum.
    var fillsTile = false
    /// The sand bar across the top. The Go tile has it only at 6x3.
    var showsBar = true
    /// The 2x2 Go tile: the title and chevrons only, smaller. The subtitle is still spoken.
    var compact = false
    /// Your crew who are out: their dots, stacked in the tile's top corner (under the bar). Empty hides them.
    var crewOut: [GoCrewDot] = []
    let onComplete: () -> Void
    @State private var progress: CGFloat = 0

    var body: some View {
        let colors = SignColors.current
        VStack(spacing: 0) {
            if showsBar { colors.goBar.frame(height: signBarHeight * 1.5) }
            Group {
                if compact {
                    compactContent
                } else if fillsTile {
                    // The grid never grows, so the sign fits its tile: full, then with less padding top and bottom
                    // (the 4x2 Go tile is a little short for the full one), then the compact title and chevrons.
                    ViewThatFits(in: .vertical) {
                        fullContent(verticalPadding: 18)
                        fullContent(verticalPadding: 10)
                        compactContent
                    }
                } else {
                    fullContent(verticalPadding: 18)
                }
            }
            .frame(
                maxWidth: .infinity, minHeight: fillsTile ? nil : 162, maxHeight: fillsTile ? .infinity : nil,
                alignment: .bottomLeading
            )
            .background(colors.goBg)
            .overlay(alignment: .leading) {
                GeometryReader { proxy in
                    colors.goFg.opacity(0.28)
                        .frame(width: proxy.size.width * progress)
                }
            }
            .overlay(alignment: .topTrailing) {
                if !crewOut.isEmpty {
                    GoCrewStack(dots: crewOut)
                        .padding(.top, 13)
                        .padding(.trailing, 12)
                        .accessibilityHidden(true)
                }
            }
            .contentShape(Rectangle())
            .holdToComplete(progress: $progress, onComplete: onComplete)
        }
        // On a light Go sign, a 1pt edge in the bar's colour, so it still stands out from the screen.
        .signEdge(SignColors.current.edge(for: .go))
        // Go sits low on the start screen, where iOS holds a still finger back while it checks for the swipe
        // home, so the fill started late unless the finger moved (the map's hold-to-stop pill had the same). While
        // Go is on screen our touches there come first; going home takes a second swipe.
        .defersSystemGestures(on: .bottom)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(
            ([eyebrow, title, subtitle] + [crewOut.isEmpty ? nil : "\(crewOut.count) of your crew out"])
                .compactMap { $0 }.joined(separator: ". ")
        )
        .accessibilityHint("Hold to start tracking")
        .accessibilityAction { onComplete() }
    }

    /// The full sign: title, subtitle and chevrons.
    private func fullContent(verticalPadding: CGFloat) -> some View {
        SignContent(
            eyebrow: eyebrow, title: title, subtitle: subtitle, titleSize: 44, icon: .chevrons,
            ink: SignColors.current.goFg, nudging: progress == 0
        )
        .padding(.horizontal, 20)
        .padding(.vertical, verticalPadding)
    }

    /// The 2x2 tile's sign, and the 4x2 one's when even the tighter full sign doesn't fit: title and chevrons only.
    private var compactContent: some View {
        HStack(alignment: .bottom, spacing: 8) {
            FittedSignTitle(title: title, size: 28)
                .frame(maxWidth: .infinity, alignment: .leading)
            SignGlyph(icon: .chevrons)
                .stroke(style: StrokeStyle(
                    lineWidth: 25 * SignIcon.stroke / SignIcon.chevrons.box.height,
                    lineCap: .round, lineJoin: .round
                ))
                .frame(width: 25 * SignIcon.chevrons.box.width / SignIcon.chevrons.box.height, height: 25)
                .modifier(ArrowNudge(active: progress == 0))
                .padding(.bottom, 6)
                .accessibilityHidden(true)
        }
        .foregroundStyle(SignColors.current.goFg)
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
    }
}

/// One crew dot on the Go sign.
struct GoCrewDot: Identifiable {
    let id: String
    let initials: String
    let color: Color
}

/// Small overlapping crew dots: up to five, then a "+N" dot for the rest.
private struct GoCrewStack: View {
    let dots: [GoCrewDot]
    private static let maxDots = 5

    var body: some View {
        let colors = SignColors.current
        let extra = dots.count - Self.maxDots
        HStack(spacing: -8) {
            ForEach(dots.prefix(Self.maxDots)) { dot in
                face(dot.initials, fill: dot.color, ink: .white)
            }
            if extra > 0 {
                face("+\(extra)", fill: colors.goFg, ink: colors.goBg)
            }
        }
    }

    /// The edge in the sign's ink keeps overlapped dots apart, and dark dots clear of a dark Go colour.
    private func face(_ text: String, fill: Color, ink: Color) -> some View {
        Text(text)
            .font(.app(size: 10, weight: .bold))
            .lineLimit(1)
            .minimumScaleFactor(0.5)
            .foregroundStyle(ink)
            .frame(width: 24, height: 24)
            .background(Circle().fill(fill))
            .padding(1.5)
            .background(Circle().fill(SignColors.current.goFg))
    }
}

/// "Back to the map", in Go's spot and size while out on a Go run: the orange sign with a drawn slice of map, not the
/// real route (option D in .ai/mockups/tile-library.html). The Status tile says "tracking", so this doesn't. At 2x2 the
/// map fills the tile, with Go's nudging chevrons in the corner and the words only spoken.
struct BackToMapTile: View {
    /// 2x2.
    let isSmall: Bool
    let action: () -> Void

    var body: some View {
        let colors = SignColors.current
        Button(action: action) {
            VStack(spacing: 0) {
                colors.accentInk.frame(height: signBarHeight)
                if isSmall {
                    MapPeek()
                        .overlay(alignment: .bottomTrailing) { chevrons }
                } else {
                    GeometryReader { proxy in
                        HStack(spacing: 0) {
                            MapPeek().frame(width: proxy.size.width * 0.3)
                            words
                                .padding(.horizontal, 12)
                                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                        }
                    }
                }
            }
            .foregroundStyle(colors.accentInk)
            .background(colors.accent)
            .signEdge(colors.edge(for: .accent))
            .contentShape(Rectangle())
        }
        .buttonStyle(.signTile(SignColors.current.accentInk))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("You're tracking. Back to the map. Tracking carries on while you're here")
        .accessibilityAddTraits(.isButton)
    }

    private var chevrons: some View {
        SignGlyph(icon: .chevrons)
            .stroke(style: StrokeStyle(
                lineWidth: 25 * SignIcon.stroke / SignIcon.chevrons.box.height, lineCap: .round, lineJoin: .round
            ))
            .foregroundStyle(SignPalette.ink)
            .frame(width: 25 * SignIcon.chevrons.box.width / SignIcon.chevrons.box.height, height: 25)
            .modifier(ArrowNudge(active: true))
            .padding(.trailing, 16)
            .padding(.bottom, 12)
    }

    /// One line when it fits (6x2), else two (4x2), stepping down in size.
    private var words: some View {
        ViewThatFits {
            line("back to the map", size: 26)
            line("back to the map", size: 22)
            line("back to\nthe map", size: 26)
            line("back to\nthe map", size: 22)
            line("back to\nthe map", size: 18)
            line("back to\nthe map", size: 14)
            Text("back to\nthe map")
                .font(SignFont.font(size: 14))
                .minimumScaleFactor(0.4)
        }
    }

    private func line(_ text: String, size: CGFloat) -> some View {
        Text(text)
            .font(SignFont.font(size: size))
            .multilineTextAlignment(.leading)
            .fixedSize()
    }
}

/// A drawn slice of map: streets, a dotted route and your dot. Fills its space, cropped like a photo. Its colours are
/// fixed, so it reads as a map under any palette.
private struct MapPeek: View {
    var body: some View {
        Canvas { context, size in
            let side = max(size.width, size.height)
            let unit = side / 100
            // The drawing is 100 units square, centred.
            context.translateBy(x: (size.width - side) / 2, y: (size.height - side) / 2)
            context.scaleBy(x: unit, y: unit)
            var streets = Path()
            for y in [30.0, 74.0] {
                streets.move(to: CGPoint(x: -10, y: y))
                streets.addLine(to: CGPoint(x: 110, y: y))
            }
            for x in [34.0, 78.0] {
                streets.move(to: CGPoint(x: x, y: -10))
                streets.addLine(to: CGPoint(x: x, y: 110))
            }
            context.stroke(streets, with: .color(Self.street), lineWidth: 7)
            var route = Path()
            route.move(to: CGPoint(x: -6, y: 96))
            route.addCurve(
                to: CGPoint(x: 28, y: 80), control1: CGPoint(x: 10, y: 92), control2: CGPoint(x: 20, y: 86)
            )
            route.addCurve(
                to: CGPoint(x: 46, y: 64), control1: CGPoint(x: 36, y: 74), control2: CGPoint(x: 40, y: 68)
            )
            context.stroke(
                route, with: .color(SignPalette.ink), style: StrokeStyle(lineWidth: 5, lineCap: .round, dash: [1, 9])
            )
            let dot = Path(ellipseIn: CGRect(x: 37, y: 51, width: 22, height: 22))
            context.fill(dot, with: .color(SignPalette.navy))
            context.stroke(dot, with: .color(.white), lineWidth: 4)
        }
        .background(Self.land)
        .clipped()
        .accessibilityHidden(true)
    }

    private static let land = Color(red: 0xF6 / 255, green: 0xEF / 255, blue: 0xE2 / 255)
    private static let street = Color(red: 0xE2 / 255, green: 0xD6 / 255, blue: 0xBF / 255)
}

/// The organiser of a nearby run, drawn small in front of its name: a dot in the tile's ink with the initials in
/// the Join / Create background, like the wordmark dot. Where those two colours are too close (under 4.5:1, the bar
/// for small text) the initials use the tile's own background instead, which always reads on its ink. The palette
/// editor previews the same rule (`orgInk` in client/public/palette-playground.html).
struct OrganiserDot: View {
    let initials: String
    let fill: Color
    let ink: Color

    init(name: String, colors: SignColors) {
        initials = RunnerCircle.initials(for: name)
        fill = colors.accentInk
        ink = Color.contrastRatio(colors.altBg, colors.accentInk) >= 4.5 ? colors.altBg : colors.accent
    }

    var body: some View {
        Text(initials)
            .font(.app(size: 9, weight: .semibold))
            .foregroundStyle(ink)
            .frame(width: 20, height: 20)
            .background(Circle().fill(fill))
    }
}

extension SignColors {
    /// The initials on the accent-coloured dot (the wordmark's and the Account tile's): white when it stands out
    /// from the accent by at least 3:1, WCAG's bar for large or bold text, else the palette's accent ink.
    var accentDotInk: Color {
        Color.contrastRatio(.white, accent) >= 3 ? .white : accentInk
    }
}

extension Color {
    /// WCAG contrast ratio between two colours, 1 to 21.
    static func contrastRatio(_ a: Color, _ b: Color) -> Double {
        let x = a.relativeLuminance, y = b.relativeLuminance
        return (max(x, y) + 0.05) / (min(x, y) + 0.05)
    }

    /// WCAG relative luminance from the colour's sRGB components.
    var relativeLuminance: Double {
        var red: CGFloat = 0, green: CGFloat = 0, blue: CGFloat = 0, alpha: CGFloat = 0
        UIColor(self).getRed(&red, green: &green, blue: &blue, alpha: &alpha)
        func linear(_ c: CGFloat) -> Double {
            let v = Double(c)
            return v <= 0.03928 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)
        }
        return 0.2126 * linear(red) + 0.7152 * linear(green) + 0.0722 * linear(blue)
    }
}

/// A public event happening near the runner, shown under Go in orange with ink text. No bar along the top (taken
/// off on 6 December 2026, with the nearby and group tiles').
/// `eyebrow` is the small caps line above the title. With an `organiser` (nearby runs) their dot goes in front of
/// the title in place of the subtitle; `subtitle` stays in the spoken label, so VoiceOver reads the name in full.
/// `nudging` gives the chevrons the Go sign's "this way" nudge, for a tile that leads somewhere (a run to join,
/// the ask to allow location); the placeholder stays still.
struct EventSignButton: View {
    /// Nil for a sign without the small line, such as the welcome screen's Join a group.
    let eyebrow: String?
    let title: String
    let subtitle: String
    var organiser: String? = nil
    var nudging = false
    /// The chevrons by default; `.enter` (the Join sign's arrow into a door) on a nearby run or group to join.
    var icon: SignIcon = .chevrons
    /// On the start screen's grid: fill the tile (6x2), the text centred in it and the subtitle on one line.
    var fillsTile = false
    /// False for the 4x2 nearby tile: the eyebrow, title and icon only. The subtitle is still spoken.
    var showsSubtitle = true
    let action: () -> Void

    var body: some View {
        let colors = SignColors.current
        Button(action: action) {
            VStack(spacing: 0) {
                Group {
                    if fillsTile {
                        // The grid never grows, so the sign fits its tile (a nearby run at 4x2):
                        // as it is, then with less padding, then without the subtitle, then the title alone.
                        ViewThatFits(in: .vertical) {
                            content(colors, padding: 12, showsSubtitle: showsSubtitle)
                            content(colors, padding: 8, showsSubtitle: showsSubtitle)
                            content(colors, padding: 8, showsSubtitle: false)
                            content(colors, padding: 8, showsEyebrow: false, showsSubtitle: false)
                        }
                    } else {
                        content(colors, padding: 12, showsSubtitle: showsSubtitle)
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: fillsTile ? .infinity : nil)
            }
            .background(colors.accent)
            .signEdge(colors.edge(for: .accent))
            .contentShape(Rectangle())
        }
        .buttonStyle(.signTile(SignColors.current.accentInk))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel([eyebrow, title, subtitle].compactMap { $0 }.joined(separator: ". "))
        .accessibilityAddTraits(.isButton)
    }

    private func content(
        _ colors: SignColors, padding: CGFloat, showsEyebrow: Bool = true, showsSubtitle: Bool = true
    ) -> some View {
        SignContent(
            eyebrow: showsEyebrow ? eyebrow : nil, title: title, subtitle: subtitle, titleSize: 28, icon: icon,
            ink: colors.accentInk, nudging: nudging,
            organiser: organiser.map { OrganiserDot(name: $0, colors: colors) }, showsSubtitle: showsSubtitle,
            subtitleLineLimit: fillsTile ? 1 : nil
        )
        .padding(.horizontal, 16)
        .padding(.vertical, padding)
    }
}

/// The welcome screen's top sign (.ai/mockups/welcome-screen.html): the Go sign's colours and sand bar, saying what the
/// app is. Not a button. Three dots (the sign's lettering, the accent, your own blue) stand for people on the map.
struct WelcomeSign: View {
    let title: String
    let subtitle: String

    var body: some View {
        let colors = SignColors.current
        VStack(spacing: 0) {
            colors.goBar.frame(height: signBarHeight * 1.5)
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: 7) {
                    Circle().fill(colors.goFg).frame(width: 15, height: 15)
                    Circle().fill(colors.accent).frame(width: 15, height: 15)
                    Circle().fill(Color(red: 0x25 / 255, green: 0x63 / 255, blue: 0xEB / 255)).frame(width: 15, height: 15)
                }
                Spacer(minLength: 28)
                VStack(alignment: .leading, spacing: signLineSpacing) {
                    FittedSignTitle(title: title, size: 44)
                    Text(subtitle)
                        .font(SignFont.font(size: signSubtitleSize))
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .padding(.horizontal, 16)
            .padding(.top, 14)
            .padding(.bottom, 18)
            .frame(maxWidth: .infinity, minHeight: 150, alignment: .leading)
            .foregroundStyle(colors.goFg)
            .background(colors.goBg)
        }
        .signEdge(colors.edge(for: .go))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(title). \(subtitle)")
        .accessibilityAddTraits(.isHeader)
    }
}

/// The nearby tile at 6x1 and 2x2 (.ai/mockups/tile-library.html, Event), and each run's row while it's open: a pin,
/// the title and, at 6x1, what a tap does. `isOpen` is nil unless tapping opens and closes the runs.
struct NearbyTile: View {
    let title: String
    let spokenLabel: String
    let icon: SignIcon
    let isRow: Bool
    var isOpen: Bool? = nil
    /// A nearby run's organiser, drawn as a dot in front of its name.
    var organiser: String? = nil
    let action: () -> Void

    var body: some View {
        let colors = SignColors.current
        Button(action: action) {
            VStack(spacing: 0) {
                Group {
                    if isRow { row } else { square }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
            }
            .background(colors.accent)
            .signEdge(colors.edge(for: .accent))
            .foregroundStyle(colors.accentInk)
            .contentShape(Rectangle())
        }
        .buttonStyle(.signTile(SignColors.current.accentInk))
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(spokenLabel)
        .accessibilityValue(isOpen.map { $0 ? "Open" : "Closed" } ?? "")
        .accessibilityAddTraits(.isButton)
    }

    private var row: some View {
        HStack(spacing: 12) {
            glyph(.pin, 26)
            if let organiser { OrganiserDot(name: organiser, colors: SignColors.current) }
            Text(title)
                .font(SignFont.font(size: 18))
                .lineLimit(1)
                .minimumScaleFactor(0.7)
                .frame(maxWidth: .infinity, alignment: .leading)
            glyph(icon, icon == .enter ? 24 : 26)
        }
        .padding(.horizontal, 14)
    }

    private var square: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                if isOpen != nil { glyph(icon, 22) }
                Spacer(minLength: 0)
                glyph(.pin, 30)
            }
            Spacer(minLength: 0)
            HStack(alignment: .top, spacing: 6) {
                if let organiser { OrganiserDot(name: organiser, colors: SignColors.current) }
                Text(title)
                    .font(SignFont.font(size: 16))
                    .lineLimit(2)
                    .minimumScaleFactor(0.7)
            }
        }
        .padding(10)
    }

    private func glyph(_ icon: SignIcon, _ height: CGFloat) -> some View {
        SignGlyph(icon: icon)
            .stroke(style: StrokeStyle(
                lineWidth: height * SignIcon.stroke / icon.box.height, lineCap: .round, lineJoin: .round
            ))
            .frame(width: height * icon.box.width / icon.box.height, height: height)
    }
}

/// The invite-code entry that used to be the inline "Have an invite code?" card: paste or type the six
/// characters, then join. Opened from the Join sign.
/// What to offer when looking up a join code went wrong (.ai/plans/scan-and-run.md): another code when that one can't
/// be joined (ended, unknown, or a watch code), or the same one again when the lookup itself failed (no signal).
enum CodeLookupRetry {
    case anotherCode
    case tryAgain

    var title: String {
        switch self {
        case .anotherCode: "Enter another code"
        case .tryAgain: "Try again"
        }
    }
}

struct JoinCodeSheet: View {
    @Binding var code: String
    let isBusy: Bool
    let onJoin: () -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(spacing: 20) {
            Text("Enter your invite code")
                .font(.title2.bold())
            // iOS's own Paste button: it reads the clipboard only when tapped, without the paste warning
            // (.ai/plans/scan-and-run.md). A link the race's web page copied gives its code.
            PasteButton(payloadType: String.self) { strings in
                let text = strings.first ?? ""
                Task { @MainActor in code = InviteLink.code(fromPasted: text) ?? text }
            }
            .labelStyle(.titleAndIcon)
            .buttonBorderShape(.capsule)
            CodeBoxField(text: $code, length: 6, autoFocus: true)
            // Next shows the group, and who will see you, before you join (the join sheet).
            Text("Next you'll see the group and who will see you, before you join.")
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
            Button("Next") {
                onJoin()
                dismiss()
            }
            .buttonStyle(.borderedProminent)
            .disabled(isBusy || code.count < 6)
            Button("Cancel", role: .cancel) { dismiss() }
                .foregroundStyle(.secondary)
        }
        .padding(32)
    }
}

/// The kinds of tile that can have an edge, each set on its own by the palette.
enum SignEdgeKind {
    /// The Go sign; its edge is the bar's colour unless the palette gives one.
    case go
    /// The orange signs: groups, nearby runs, Back to the map.
    case accent
    /// Join and Create.
    case alt
    /// The small tiles, crew and status.
    case small
}

/// The palette's choice of edge for each kind of tile: true always, false never, nil to decide by contrast.
struct SignBorders: Equatable {
    var go: Bool? = nil
    var accent: Bool? = nil
    var alt: Bool? = nil
    var small: Bool? = nil
    /// The colour of the edge, nil for the tile's text colour (for Go, its bar's).
    var goColor: Color? = nil
    var accentColor: Color? = nil
    var altColor: Color? = nil
    var smallColor: Color? = nil
}

extension SignColors {
    /// The colour for a kind of tile's edge, or nil for none. The palette can say always or never; otherwise the tile
    /// gets one when it is too close to the screen to stand out (under the 3:1 that buttons need).
    func edge(for kind: SignEdgeKind) -> Color? {
        let (background, ink, setting): (Color, Color, Bool?) = switch kind {
        case .go: (goBg, borders.goColor ?? goBar, borders.go)
        case .accent: (accent, borders.accentColor ?? accentInk, borders.accent)
        case .alt: (altBg, borders.altColor ?? altFg, borders.alt)
        case .small: (altBg, borders.smallColor ?? altFg, borders.small)
        }
        if let setting { return setting ? ink : nil }
        return Color.contrastRatio(background, screen ?? .white) < 3 ? ink : nil
    }
}

extension View {
    /// An edge just inside the tile, in `color` (1pt unless `width` says otherwise); nothing when nil. See
    /// `SignColors.edge(for:)`.
    func signEdge(_ color: Color?, width: CGFloat = 1) -> some View {
        overlay {
            if let color {
                Rectangle().strokeBorder(color, lineWidth: width).allowsHitTesting(false)
            }
        }
    }
}

/// Tiles' press feedback: the tile's text colour laid over it at 8% while pressed, so a light tile darkens and a dark one
/// lightens. Replaces the plain style's fade. The Go sign has its own hold fill instead.
struct SignTileButtonStyle: ButtonStyle {
    let ink: Color

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .overlay {
                if configuration.isPressed {
                    ink.opacity(0.08).allowsHitTesting(false)
                }
            }
    }
}

extension ButtonStyle where Self == SignTileButtonStyle {
    /// See `SignTileButtonStyle`.
    static func signTile(_ ink: Color) -> SignTileButtonStyle { SignTileButtonStyle(ink: ink) }
}
