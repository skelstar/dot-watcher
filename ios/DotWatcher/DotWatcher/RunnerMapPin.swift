import SwiftUI

/// A map marker for a runner: the existing `RunnerCircle` avatar, upright and never rotating,
/// with a small chevron that orbits the circle's edge to show compass heading — mirrors the
/// web client's `Arrow.tsx` marker (upright dot + orbiting chevron), scaled to `size`.
///
/// When `isStale` (no position update for `MapPinAge.staleAfter`), renders the web
/// client's "sleep" style instead: white fill, colored outline/initials, gently pulsing, no
/// chevron — signals the runner may have stopped moving or lost signal.
///
/// When `isDisconnected` (no position update for `MapPinAge.disconnectedAfter`, a longer
/// threshold than `isStale`), renders a further, static style instead: transparent fill, dashed
/// outline, initials, no pulse — signals the runner likely isn't sending data at all anymore.
struct RunnerMapPin: View {
    let name: String
    /// What the letters are drawn from, when that isn't `name` (which also picks the colour).
    var label: String?
    var size: CGFloat = 36
    var isHighlighted: Bool = false
    /// Someone in a group with you who isn't crew: a pale, solid version of their colour, with the
    /// initials in the full colour so they still read. Crew keep the bright fill.
    var isFaint: Bool = false
    var heading: Double?
    var isStale: Bool = false
    var isDisconnected: Bool = false
    /// Own dot while sharing: how much of the send interval is left (1 just after a send, 0 at the
    /// next). Drawn as a white ring round the dot that sweeps away toward the next send, like Android's.
    var sendCountdown: Double?

    /// The circle itself renders smaller than `size` while the label keeps its normal
    /// proportional font size (computed from the full `size`), so shrinking the dot doesn't
    /// shrink the initials.
    private var circleSize: CGFloat { Self.circleSize(for: size) }

    /// The drawn circle's diameter for a pin of `size`, so other markers can size themselves to it.
    static func circleSize(for size: CGFloat) -> CGFloat { size * 0.75 }

    /// The local user's own pin always uses `RunnerColorPalette.currentUser` (matching the app
    /// title badge) so it's unambiguous at a glance; every other runner gets a stable color
    /// hashed from their name (`RunnerColorPalette`), matching the web client's per-runner
    /// coloring. Also used for the chevron so it reads as part of the same dot instead of a
    /// separate white shape that's hard to see against light map backgrounds.
    private var dotColor: Color { isHighlighted ? RunnerColorPalette.currentUser : RunnerColorPalette.color(for: name) }
    private var fillColor: Color { isFaint && !isHighlighted ? RunnerColorPalette.faint(dotColor) : dotColor }

    var body: some View {
        if isDisconnected {
            RunnerCircle(name: name, label: label, size: circleSize, fontSize: size * 0.3, fillColor: dotColor, isDisconnected: true)
        } else if isStale {
            SleepPin(name: label ?? name, size: circleSize, color: dotColor)
        } else {
            ZStack {
                RunnerCircle(
                    name: name, label: label, size: circleSize, fontSize: size * 0.3, fillColor: fillColor,
                    labelColor: isFaint && !isHighlighted ? dotColor : nil)
                if let sendCountdown {
                    SendCountdownRing(remaining: sendCountdown, diameter: circleSize)
                }
                if let heading {
                    // The chevron sits near the top of a full-pin-size transparent frame, then
                    // the whole frame rotates around its own center — which is the pin's
                    // center — so the chevron orbits the dot's edge exactly like the web's
                    // `rotate(heading, CX, CY)` transform.
                    ChevronShape()
                        .stroke(dotColor, style: StrokeStyle(lineWidth: size * 0.09, lineCap: .round, lineJoin: .round))
                        .frame(width: size * 0.27, height: size * 0.14)
                        .shadow(color: .black.opacity(0.4), radius: 1, y: 1)
                        .padding(.top, -size * 0.12)
                        .frame(width: size, height: size, alignment: .top)
                        .rotationEffect(.degrees(heading))
                }
            }
        }
    }
}

/// The own dot's border while sharing: a white arc from the top, clockwise, that shrinks to nothing
/// at each send, over a faint full ring. Same proportions as Android's (a 3dp stroke on a 35dp dot).
private struct SendCountdownRing: View {
    let remaining: Double
    let diameter: CGFloat

    var body: some View {
        let width = diameter * 3 / 35
        ZStack {
            Circle()
                .stroke(Color.white.opacity(0.3), lineWidth: width)
            if remaining > 0 {
                Circle()
                    .trim(from: 0, to: min(remaining, 1))
                    .stroke(Color.white, style: StrokeStyle(lineWidth: width, lineCap: .round))
                    .rotationEffect(.degrees(-90))
            }
        }
        .frame(width: diameter, height: diameter)
    }
}

private struct SleepPin: View {
    let name: String
    let size: CGFloat
    let color: Color

    @State private var isPulsing = false

    var body: some View {
        Circle()
            .fill(Color.white)
            .overlay(Circle().stroke(color, lineWidth: 2))
            .frame(width: size, height: size)
            .shadow(color: .black.opacity(0.45), radius: 2, y: 1)
            .overlay {
                Text(RunnerCircle.initials(for: name))
                    .font(.app(size: size * 0.3, weight: .bold))
                    .foregroundStyle(color)
            }
            .scaleEffect(isPulsing ? 1.05 : 0.85)
            .opacity(isPulsing ? 0.7 : 0.35)
            .onAppear {
                withAnimation(.easeInOut(duration: 1.4).repeatForever(autoreverses: true)) {
                    isPulsing = true
                }
            }
    }
}

private struct ChevronShape: Shape {
    func path(in rect: CGRect) -> Path {
        var path = Path()
        path.move(to: CGPoint(x: rect.minX, y: rect.maxY))
        path.addLine(to: CGPoint(x: rect.midX, y: rect.minY))
        path.addLine(to: CGPoint(x: rect.maxX, y: rect.maxY))
        return path
    }
}
