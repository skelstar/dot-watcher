import CoreLocation
import SwiftUI

// Scan and Run (.ai/plans/scan-and-run.md, "Initials or number"): a group shows people by their initials, as before,
// or by the number they were given (a bib, a sail number). The organiser picks when making the group, and it can't
// change. In a number group everyone types their number to join, signed in or not, plus an optional name.

/// How a group shows people. Anything a newer server sends that this build doesn't know reads as initials.
enum GroupShownBy: String, CaseIterable, Identifiable {
    case initials
    case number

    var id: String { rawValue }

    init(stored: String?) {
        self = GroupShownBy(rawValue: stored?.lowercased() ?? "") ?? .initials
    }

    var name: String {
        switch self {
        case .initials: "Initials"
        case .number: "Number"
        }
    }

    /// The line under the picker for the choice.
    var note: String {
        switch self {
        case .initials: "Everyone is shown by their initials, as in any group."
        case .number: "People who join type the number they were given, like a bib. You're shown by your initials, and crew still see initials."
        }
    }
}

/// A race number as the server takes it: 1 to 6 letters or digits. Spaces are dropped and letters made capitals, so
/// "nzl 32" is NZL32 (the server's `RaceNumber`).
enum RaceNumber {
    static let maxLength = 6
    static let maxNameLength = 40

    /// What the number field keeps of what was typed.
    static func clean(_ value: String) -> String {
        String(value.uppercased().filter { $0.isASCII && ($0.isLetter || $0.isNumber) }.prefix(maxLength))
    }

    /// Whether the field holds a number the server will take (the field cleans as it's typed).
    static func isValid(_ value: String) -> Bool {
        !value.isEmpty && clean(value) == value
    }
}

extension NearbyEvent {
    var shownByChoice: GroupShownBy { GroupShownBy(stored: shownBy) }
}

extension SessionMembership {
    var shownByChoice: GroupShownBy { GroupShownBy(stored: shownBy) }
}

// MARK: - New group sheet

/// "People are shown by": Initials or Number, each with a small picture, on the New group sheet.
struct ShownByPicker: View {
    @Binding var shownBy: GroupShownBy

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("People are shown by")
                .font(.app(.body, weight: .semibold))
                .accessibilityAddTraits(.isHeader)
            HStack(spacing: 8) {
                ForEach(GroupShownBy.allCases) { option in
                    Button {
                        withAnimation(.easeOut(duration: 0.15)) { shownBy = option }
                    } label: {
                        VStack(spacing: 6) {
                            ShownByPicture(shownBy: option)
                                .frame(height: 52)
                            Text(option.name)
                                .font(.app(.footnote, weight: .semibold))
                                .foregroundStyle(.primary)
                        }
                        .frame(maxWidth: .infinity)
                        .padding(8)
                        .background(Color(.systemBackground), in: RoundedRectangle(cornerRadius: 12))
                        .overlay(
                            RoundedRectangle(cornerRadius: 12)
                                .stroke(option == shownBy ? Color.accentColor : Color(.systemGray4),
                                        lineWidth: option == shownBy ? 2.5 : 1.5)
                        )
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(option.name)
                    .accessibilityHint(option.note)
                    .accessibilityAddTraits(option == shownBy ? [.isSelected] : [])
                }
            }
            Text(shownBy.note + (shownBy == .number ? " This can't be changed once the group is made." : ""))
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// A small picture of the choice: an initials dot, or a small dot with a number tag running up and to the right.
struct ShownByPicture: View {
    let shownBy: GroupShownBy

    var body: some View {
        switch shownBy {
        case .initials:
            Text("JT")
                .font(.system(size: 13, weight: .bold))
                .foregroundStyle(.white)
                .frame(width: 33, height: 33)
                .background(Circle().fill(Color(red: 0x6A / 255, green: 0x3F / 255, blue: 0xB5 / 255)))
                .overlay(Circle().stroke(.white, lineWidth: 2))
                .accessibilityHidden(true)
        case .number:
            RaceNumberTag(number: "214")
                .accessibilityHidden(true)
        }
    }
}

/// A runner shown by number: a small dot, and the number in a tag that runs up and to the right at 45°, its square
/// point aimed at the dot (.ai/plans/scan-and-run.md, "Race numbers on the map"). Drawn here for pictures; the
/// map's own tags come in a later step.
struct RaceNumberTag: View {
    let number: String
    var color = Color(red: 0xC2 / 255, green: 0x18 / 255, blue: 0x5B / 255)

    var body: some View {
        ZStack(alignment: .bottomLeading) {
            HStack(spacing: 0) {
                // The square point: a square turned 45°, half hidden under the tag's body.
                Rectangle()
                    .fill(color)
                    .frame(width: 12, height: 12)
                    .rotationEffect(.degrees(45))
                    .offset(x: 6)
                Text(number)
                    .font(.system(size: 12, weight: .bold, design: .monospaced))
                    .foregroundStyle(.white)
                    .padding(.horizontal, 5)
                    .frame(height: 17)
                    .background(color)
            }
            .rotationEffect(.degrees(-45), anchor: .leading)
            .offset(x: 9, y: -8)
            Circle()
                .fill(color)
                .overlay(Circle().stroke(.white, lineWidth: 2))
                .frame(width: 14, height: 14)
        }
        .frame(width: 60, height: 50, alignment: .bottomLeading)
    }
}

/// Where a runner's race-number tag goes on the map (.ai/plans/scan-and-run.md, "Race numbers on the map"). On its
/// own, a tag starts just beside its dot. When runners are close on screen, their tags group together: flush along
/// their long edges, in the same left-to-right order as the dots, moved a little up and to the right of them, each
/// joined to its dot by a thin line.
enum RaceTagLayout {
    /// Dots closer than this on screen, in points, share a group (and anyone close to one of them).
    static let groupDistance: CGFloat = 40
    /// The tag's height: also how far apart grouped tags sit, so their long edges touch.
    static let tagHeight: CGFloat = 17
    /// The small dot's radius, and the gap between it and a tag on its own.
    static let dotRadius: CGFloat = 7
    static let gap: CGFloat = 3
    /// How far a group sits from the middle of its dots, up and to the right.
    static let lift: CGFloat = 34

    /// Along a tag (up and to the right), and across tags (down and to the right, so later tags sit further right).
    static let along = CGVector(dx: 1 / 2.squareRoot(), dy: -1 / 2.squareRoot())
    static let across = CGVector(dx: 1 / 2.squareRoot(), dy: 1 / 2.squareRoot())
    /// A tag on its own: its point just beside the dot, up and to the right.
    static let alone = CGVector(dx: along.dx * (dotRadius + gap), dy: along.dy * (dotRadius + gap))

    /// From each dot to where its tag's point goes, for dots at `points` (screen points, any origin), by id.
    static func offsets(_ points: [String: CGPoint]) -> [String: CGVector] {
        var result: [String: CGVector] = [:]
        for group in groups(points) {
            guard group.count > 1 else {
                result[group[0]] = alone
                continue
            }
            // Left to right as the dots are; top to bottom where two are level.
            let ordered = group.sorted {
                let a = points[$0]!, b = points[$1]!
                return a.x != b.x ? a.x < b.x : a.y < b.y
            }
            let centre = CGPoint(
                x: group.map { points[$0]!.x }.reduce(0, +) / CGFloat(group.count),
                y: group.map { points[$0]!.y }.reduce(0, +) / CGFloat(group.count))
            let base = CGPoint(x: centre.x + along.dx * lift, y: centre.y + along.dy * lift)
            let middle = CGFloat(group.count - 1) / 2
            for (index, id) in ordered.enumerated() {
                let shift = (CGFloat(index) - middle) * tagHeight
                let tip = CGPoint(x: base.x + across.dx * shift, y: base.y + across.dy * shift)
                let dot = points[id]!
                result[id] = CGVector(dx: tip.x - dot.x, dy: tip.y - dot.y)
            }
        }
        return result
    }

    /// The ids in groups: any two dots within `groupDistance` are in the same one.
    static func groups(_ points: [String: CGPoint]) -> [[String]] {
        let ids = points.keys.sorted()
        var parent = Dictionary(uniqueKeysWithValues: ids.map { ($0, $0) })
        func root(_ id: String) -> String {
            var id = id
            while parent[id]! != id { id = parent[id]! }
            return id
        }
        for (i, a) in ids.enumerated() {
            for b in ids[(i + 1)...] {
                let p = points[a]!, q = points[b]!
                if hypot(p.x - q.x, p.y - q.y) < groupDistance { parent[root(a)] = root(b) }
            }
        }
        return Dictionary(grouping: ids, by: root).values.map { $0 }
    }

    /// Dots as screen points, for `offsets`, from their coordinates and the map's scale (metres per point). North is
    /// up and the map doesn't rotate, so a flat projection about their middle latitude is close enough at this size.
    static func screenPoints(_ coordinates: [String: CLLocationCoordinate2D], metersPerPoint: Double) -> [String: CGPoint] {
        guard metersPerPoint > 0, let any = coordinates.values.first else { return [:] }
        let metersPerDegree = 111_320.0
        let lonScale = metersPerDegree * cos(any.latitude * .pi / 180)
        return coordinates.mapValues { c in
            CGPoint(x: c.longitude * lonScale / metersPerPoint, y: -c.latitude * metersPerDegree / metersPerPoint)
        }
    }
}

/// The tag itself: the number on a band with a square point (a 90° corner) at its leading end. Drawn level; the map
/// turns it 45°.
private struct RaceTagBody: View {
    let number: String
    let color: Color

    var body: some View {
        HStack(spacing: 0) {
            TagPoint()
                .fill(color)
                .frame(width: RaceTagLayout.tagHeight / 2, height: RaceTagLayout.tagHeight)
            Text(number)
                .font(.system(size: 12, weight: .bold, design: .monospaced))
                .foregroundStyle(.white)
                .padding(.horizontal, 5)
                .frame(height: RaceTagLayout.tagHeight)
                .background(color)
        }
        .fixedSize()
    }
}

/// A right-angled point aimed left: its tip at the middle of the leading edge.
private struct TagPoint: Shape {
    func path(in rect: CGRect) -> Path {
        Path { path in
            path.move(to: CGPoint(x: rect.minX, y: rect.midY))
            path.addLine(to: CGPoint(x: rect.maxX, y: rect.minY))
            path.addLine(to: CGPoint(x: rect.maxX, y: rect.maxY))
            path.closeSubpath()
        }
    }
}

/// A runner's dot and tag as the map draws them, in a square frame just big enough for this number: the Dot size
/// choices. The dot sits in the bottom-left corner and the tag runs up and to the right, whole however long it is.
struct RaceNumberSwatch: View {
    let number: String
    let color: Color

    /// The frame's width and height: the dot's radius, then how far the tag's top corner reaches from the dot's middle.
    /// 7.5 is a little over one bold 12 pt monospaced character, and 10 is the padding around the number.
    static func side(_ number: String) -> CGFloat {
        let length = RaceTagLayout.tagHeight / 2 + CGFloat(number.count) * 7.5 + 10
        let reach = RaceTagLayout.dotRadius + RaceTagLayout.gap + length + RaceTagLayout.tagHeight / 2
        return RaceTagLayout.dotRadius + reach / 2.squareRoot()
    }

    var body: some View {
        let side = Self.side(number)
        let centre = CGPoint(x: RaceTagLayout.dotRadius, y: side - RaceTagLayout.dotRadius)
        ZStack(alignment: .topLeading) {
            Color.clear
                .frame(width: 0, height: 0)
                .overlay(alignment: .leading) {
                    RaceTagBody(number: number, color: color)
                        .rotationEffect(.degrees(-45), anchor: .leading)
                }
                .position(x: centre.x + RaceTagLayout.alone.dx, y: centre.y + RaceTagLayout.alone.dy)
            Circle()
                .fill(color)
                .overlay(Circle().stroke(.white, lineWidth: 2))
                .frame(width: 2 * RaceTagLayout.dotRadius, height: 2 * RaceTagLayout.dotRadius)
                .position(centre)
        }
        .frame(width: side, height: side)
    }
}

/// A runner on the map in a group shown by number (.ai/plans/scan-and-run.md, "Race numbers on the map"): the small
/// dot exactly on their position (the middle of the marker), and their whole number on a tag whose point sits at
/// `tagOffset` from the dot (`RaceTagLayout`). A tag moved away into a group is joined to its dot by a thin line. A
/// stale position is drawn faded.
struct RaceNumberMapPin: View {
    let number: String
    let color: Color
    var tagOffset = RaceTagLayout.alone
    var isStale = false

    /// The marker's frame: room for a grouped tag a few tags away, at full length.
    static let markerSize = CGSize(width: 300, height: 300)

    var body: some View {
        let centre = CGPoint(x: Self.markerSize.width / 2, y: Self.markerSize.height / 2)
        let tip = CGPoint(x: centre.x + tagOffset.dx, y: centre.y + tagOffset.dy)
        let grouped = hypot(tagOffset.dx, tagOffset.dy) > RaceTagLayout.dotRadius + RaceTagLayout.gap + 1
        ZStack(alignment: .topLeading) {
            if grouped {
                Path { path in
                    path.move(to: centre)
                    path.addLine(to: tip)
                }
                .stroke(color, lineWidth: 1.2)
            }
            // The tag's leading tip on `tip`, then turned 45° about it.
            Color.clear
                .frame(width: 0, height: 0)
                .overlay(alignment: .leading) {
                    RaceTagBody(number: number, color: color)
                        .rotationEffect(.degrees(-45), anchor: .leading)
                }
                .position(tip)
            Circle()
                .fill(color)
                .overlay(Circle().stroke(.white, lineWidth: 2))
                .frame(width: 2 * RaceTagLayout.dotRadius, height: 2 * RaceTagLayout.dotRadius)
                .position(centre)
        }
        .frame(width: Self.markerSize.width, height: Self.markerSize.height)
        .opacity(isStale ? 0.5 : 1)
        .accessibilityElement()
        .accessibilityLabel("Number \(number)")
    }
}

// MARK: - Join sheet

/// "Your number" and an optional name, on the join sheet of a group that shows people by number.
struct RaceNumberFields: View {
    @Binding var number: String
    @Binding var name: String
    @FocusState private var numberFocused: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Your number")
                .font(.app(.body, weight: .semibold))
            TextField("214", text: $number)
                .font(.system(.title3, design: .monospaced).weight(.bold))
                .textFieldStyle(.roundedBorder)
                .textInputAutocapitalization(.characters)
                .autocorrectionDisabled()
                .focused($numberFocused)
                .onChange(of: number) { _, value in
                    let cleaned = RaceNumber.clean(value)
                    if cleaned != value { number = cleaned }
                }
                .accessibilityLabel("Your number")
            Text("The number you were given, like your bib. Everyone in the group sees you by it.")
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            TextField("Name (optional)", text: $name)
                .textFieldStyle(.roundedBorder)
                .textContentType(.name)
                .onChange(of: name) { _, value in
                    if value.count > RaceNumber.maxNameLength { name = String(value.prefix(RaceNumber.maxNameLength)) }
                }
            Text("Only the organiser sees your name.")
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
        }
        .onAppear { numberFocused = number.isEmpty }
    }
}

/// A guest's last group (.ai/plans/scan-and-run.md): enough to say "Ridge Run 50k has ended" and when their data is
/// deleted, 30 days after it ends, once the server has stopped listing it. Kept in UserDefaults across launches.
struct GuestLastGroup: Codable, Equatable {
    let name: String
    let endsAt: String?

    private static let key = "guestLastGroup"

    static var stored: GuestLastGroup? {
        UserDefaults.standard.data(forKey: key).flatMap { try? JSONDecoder().decode(GuestLastGroup.self, from: $0) }
    }

    static func store(_ group: GuestLastGroup?) {
        if let group, let data = try? JSONEncoder().encode(group) {
            UserDefaults.standard.set(data, forKey: key)
        } else {
            UserDefaults.standard.removeObject(forKey: key)
        }
    }

    /// When the guest's data is deleted: 30 days after the group ends. Nil when the end isn't known.
    var deletedOn: Date? {
        GroupTime.parse(endsAt ?? "").flatMap { Calendar.current.date(byAdding: .day, value: 30, to: $0) }
    }
}
