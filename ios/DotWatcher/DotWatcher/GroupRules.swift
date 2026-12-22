import SwiftUI

// Who sees who: a group's rule (plan: .ai/plans/group-rules.md, mock-up: .ai/mockups/group-rules.html). The organiser
// picks it when making the group and can only make it stricter later. The server enforces it (CasualVisibility);
// everything here only explains it.

enum GroupRule: String, CaseIterable, Identifiable {
    /// Members see each other by name. The default, and every group from an older server.
    case everyone
    /// "No names": members see each other as dots without a name, at any distance. Crew and the organiser by name.
    case anon
    /// "Organiser only": only the organiser sees members; members see nobody in the group, not even their crew.
    case organiser

    var id: String { rawValue }

    /// The rule as the server sent it. Missing (an older server) is Everyone; anything unknown, which a newer server
    /// could send, is read as the strictest, so the app never promises more than the server shows.
    init(server value: String?) {
        guard let value else { self = .everyone; return }
        self = GroupRule(rawValue: value) ?? .organiser
    }

    /// The one word under its picture.
    var name: String {
        switch self {
        case .everyone: "Everyone"
        case .anon: "No names"
        case .organiser: "Organiser only"
        }
    }

    /// How far it hides; a group's rule can only move up.
    var strictness: Int {
        switch self {
        case .everyone: 0
        case .anon: 1
        case .organiser: 2
        }
    }

    /// Under the pictures on the New group sheet, said to the organiser.
    var note: String {
        switch self {
        case .everyone: "Members see each other by name."
        case .anon: "Members see where everyone is, but not who. Their crew and you still show by name."
        case .organiser: "Members see nobody, not even their crew or you. Only you see everyone. For a rogaine."
        }
    }

    /// The New group sheet's "who sees you" line, said to the organiser.
    var organiserSeesLine: String {
        switch self {
        case .everyone, .anon: "Everyone in the group sees your name and location while you're tracking on Go."
        case .organiser: "Nobody in the group sees you. You see everyone in it until it ends."
        }
    }

    /// Follows "Ends <time>." on the New group sheet.
    var afterEnd: String {
        switch self {
        case .everyone: "After that, members who aren't your crew no longer see who you are."
        case .anon: "After that, members who aren't crew see each other as anyone else would: a grey dot nearby, or nothing."
        case .organiser: "After that, you stop seeing them, and they see their crew again."
        }
    }

    /// The join sheet's line: what joining means for the person joining. `organiser` is the organiser's name.
    /// A guest has no crew, so theirs doesn't mention one.
    func joinLine(organiser: String?, until: String?, isGuest: Bool = false) -> String {
        let who = organiser ?? "The organiser"
        switch self {
        case .everyone:
            return "Everyone in this group sees you by name on their map, wherever they are, while you're tracking."
        case .anon:
            return "Everyone in this group sees your dot, but not who you are. " + (isGuest ? "\(who) sees who you are." : "\(who) and your crew see who you are.")
        case .organiser:
            let end = until.map { ", until \($0)" } ?? ", until it ends"
            let others = isGuest ? "" : ", not even your crew"
            return "Nobody else in this group can see you\(others). Only \(who) can\(end)."
        }
    }

    /// For a member, in their group card and "Who can see me": who sees them while they're out. `until` is a phrase
    /// such as "until it ends".
    func memberLine(organiser: String?, until: String, isGuest: Bool = false) -> String {
        switch self {
        case .everyone:
            return "Everyone in it sees you by name \(until)."
        case .anon:
            return "Everyone in it sees your dot but not your name \(until). \(organiser ?? "The organiser") " + (isGuest ? "sees who you are." : "and your crew see who you are.")
        case .organiser:
            let others = isGuest ? "not even the group" : "not the group, your crew or anyone nearby"
            return "Only \(organiser ?? "the organiser") sees you \(until). Nobody else does: \(others)."
        }
    }

    /// For the organiser, on their own group card.
    var organiserCardLine: String {
        switch self {
        case .everyone: "Members see each other by name."
        case .anon: "Members see each other's dots, but not their names. You see everyone by name."
        case .organiser: "Only you see members. They see nobody in the group, not even their crew."
        }
    }

    /// The strictest rule among some groups (for a line covering all of them).
    static func strictest(_ groups: [SessionMembership]) -> GroupRule {
        groups.map(\.rule).max { $0.strictness < $1.strictness } ?? .everyone
    }
}

extension SessionMembership {
    var rule: GroupRule { GroupRule(server: visibility) }
}

extension NearbyEvent {
    var rule: GroupRule { GroupRule(server: visibility) }
}

// MARK: - Pictures

/// One person's map under a rule: the same six people in the same places, so only the rule changes. A member's map
/// by default; `asOrganiser` draws the organiser's, which is the same under every rule (everyone by initials).
/// A dashed ring marks someone who is there but hidden: on the real map nothing is drawn. Decorative.
struct GroupRulePicture: View {
    let rule: GroupRule
    var asOrganiser = false

    private enum Look { case named, faint, noName, hidden }

    private struct Person {
        let id: String
        let spot: CGPoint
        let initials: String
        let color: Color
    }

    private struct Drawn: Identifiable {
        let person: Person
        let look: Look
        var id: String { person.id }
    }

    private static let grid = CGSize(width: 160, height: 104)
    private static let me = CGPoint(x: 80, y: 58)
    private static let organiser = Person(id: "org", spot: CGPoint(x: 34, y: 30), initials: "MI",
                                          color: Color(red: 0x1F / 255, green: 0x33 / 255, blue: 0x50 / 255))
    private static let crewMate = Person(id: "crew", spot: CGPoint(x: 128, y: 26), initials: "JO",
                                         color: Color(red: 0x0A / 255, green: 0x8F / 255, blue: 0x6C / 255))
    private static let members = [
        Person(id: "m1", spot: CGPoint(x: 26, y: 82), initials: "AK", color: Color(red: 0xC2 / 255, green: 0x18 / 255, blue: 0x5B / 255)),
        Person(id: "m2", spot: CGPoint(x: 108, y: 76), initials: "TE", color: Color(red: 0x6A / 255, green: 0x3F / 255, blue: 0xB5 / 255)),
        Person(id: "m3", spot: CGPoint(x: 140, y: 88), initials: "RU", color: Color(red: 0xB2 / 255, green: 0x6A / 255, blue: 0x00 / 255)),
    ]
    /// On the organiser's map, the member whose map the other pictures show, where the blue dot was.
    private static let viewerAsMember = Person(id: "ki", spot: me, initials: "KI",
                                               color: Color(red: 0x2F / 255, green: 0x80 / 255, blue: 0xED / 255))
    static let greyDot = Color(red: 0x9E / 255, green: 0xA3 / 255, blue: 0xA8 / 255)

    private var drawn: [Drawn] {
        if asOrganiser {
            return ([Self.crewMate] + Self.members + [Self.viewerAsMember]).map { Drawn(person: $0, look: .named) }
        }
        let memberLook: Look = switch rule {
        case .everyone: .faint
        case .anon: .noName
        case .organiser: .hidden
        }
        let closeLook: Look = rule == .organiser ? .hidden : .named
        return [Drawn(person: Self.organiser, look: closeLook), Drawn(person: Self.crewMate, look: closeLook)]
            + Self.members.map { Drawn(person: $0, look: memberLook) }
    }

    /// The flag marks the organiser wherever they're drawn: the blue dot on their own map, else a named dot.
    private var showsFlag: Bool { asOrganiser || rule != .organiser }

    var body: some View {
        GeometryReader { geometry in
            let scale = geometry.size.width / Self.grid.width
            ZStack(alignment: .topLeading) {
                Color(red: 0xE4 / 255, green: 0xEC / 255, blue: 0xD9 / 255)
                Ellipse()
                    .fill(Color(red: 0xCF / 255, green: 0xE0 / 255, blue: 0xF3 / 255))
                    .frame(width: 52 * scale, height: 28 * scale)
                    .position(x: 130 * scale, y: 58 * scale)
                Path { path in
                    path.move(to: CGPoint(x: -5 * scale, y: 70 * scale))
                    path.addCurve(to: CGPoint(x: 120 * scale, y: 62 * scale),
                                  control1: CGPoint(x: 40 * scale, y: 60 * scale), control2: CGPoint(x: 70 * scale, y: 90 * scale))
                    path.addCurve(to: CGPoint(x: 170 * scale, y: 40 * scale),
                                  control1: CGPoint(x: 150 * scale, y: 48 * scale), control2: CGPoint(x: 160 * scale, y: 40 * scale))
                }
                .stroke(Color.white.opacity(0.9), lineWidth: 7 * scale)
                Path { path in
                    path.move(to: CGPoint(x: 60 * scale, y: -5 * scale))
                    path.addCurve(to: CGPoint(x: 70 * scale, y: 110 * scale),
                                  control1: CGPoint(x: 66 * scale, y: 30 * scale), control2: CGPoint(x: 52 * scale, y: 60 * scale))
                }
                .stroke(Color.white.opacity(0.8), lineWidth: 4 * scale)

                ForEach(drawn) { item in
                    personDot(item.person, look: item.look, scale: scale)
                        .position(x: item.person.spot.x * scale, y: item.person.spot.y * scale)
                }
                let you = asOrganiser ? Self.organiser.spot : Self.me
                selfDot(scale: scale)
                    .position(x: you.x * scale, y: you.y * scale)
                if showsFlag {
                    flag(scale: scale)
                        .position(x: (Self.organiser.spot.x + 12) * scale, y: (Self.organiser.spot.y - 16) * scale)
                }
            }
        }
        .aspectRatio(Self.grid.width / Self.grid.height, contentMode: .fit)
        .clipShape(RoundedRectangle(cornerRadius: 9))
        .accessibilityHidden(true)
    }

    @ViewBuilder
    private func personDot(_ person: Person, look: Look, scale: CGFloat) -> some View {
        let size = 22 * scale
        switch look {
        case .hidden:
            Circle()
                .stroke(Color(red: 0x7D / 255, green: 0x85 / 255, blue: 0x80 / 255),
                        style: StrokeStyle(lineWidth: 1.6, dash: [3, 3]))
                .opacity(0.75)
                .frame(width: size, height: size)
        case .noName:
            GroupAnonDot(size: size)
        case .named, .faint:
            let faint = look == .faint
            Circle()
                .fill(faint ? person.color.opacity(0.22) : person.color)
                .background(Circle().fill(.white))
                .overlay(Circle().stroke(.white, lineWidth: 2))
                .frame(width: size, height: size)
                .overlay {
                    Text(person.initials)
                        .font(.app(size: 9 * scale, weight: .bold))
                        .foregroundStyle(faint ? person.color : .white)
                }
        }
    }

    private func selfDot(scale: CGFloat) -> some View {
        Circle()
            .fill(RunnerColorPalette.currentUser)
            .overlay(Circle().stroke(.white, lineWidth: 2.5))
            .frame(width: 14 * scale, height: 14 * scale)
            .background(Circle().fill(RunnerColorPalette.currentUser.opacity(0.15)).frame(width: 30 * scale, height: 30 * scale))
    }

    /// The organiser's flag, beside their dot.
    private func flag(scale: CGFloat) -> some View {
        Path { path in
            path.move(to: CGPoint(x: 0, y: 0))
            path.addLine(to: CGPoint(x: 9 * scale, y: 3.5 * scale))
            path.addLine(to: CGPoint(x: 0, y: 7 * scale))
            path.closeSubpath()
        }
        .fill(Color(red: 0xF2 / 255, green: 0x8C / 255, blue: 0x28 / 255))
        .overlay(alignment: .topLeading) {
            Rectangle().fill(Color(red: 0x1F / 255, green: 0x33 / 255, blue: 0x50 / 255))
                .frame(width: 1.4 * scale, height: 12 * scale)
        }
        .frame(width: 10 * scale, height: 12 * scale)
    }
}

/// Someone in a "No names" group with you: a grey dot with "?" like a stranger's, edged in the group yellow so the two
/// can be told apart. Used on the Go map and in the pictures.
struct GroupAnonDot: View {
    let size: CGFloat

    var body: some View {
        Circle()
            .fill(GroupRulePicture.greyDot)
            .overlay(Circle().stroke(WhoSeesYouStrip.groupStroke, lineWidth: max(2, size * 0.1)))
            .frame(width: size, height: size)
            .overlay {
                Text("?")
                    .font(.app(size: size * 0.45, weight: .bold))
                    .foregroundStyle(.white)
            }
    }
}

/// The New group sheet's "Who sees who": three pictures with one word each, then the chosen rule as a member's map
/// beside the organiser's, and one line.
struct GroupRulePicker: View {
    @Binding var rule: GroupRule

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Who sees who")
                .font(.app(.body, weight: .semibold))
                .accessibilityAddTraits(.isHeader)
            HStack(spacing: 8) {
                ForEach(GroupRule.allCases) { option in
                    Button {
                        withAnimation(.easeOut(duration: 0.15)) { rule = option }
                    } label: {
                        VStack(spacing: 4) {
                            GroupRulePicture(rule: option)
                            Text(option.name)
                                .font(.app(.footnote, weight: .semibold))
                                .foregroundStyle(.primary)
                                .lineLimit(1)
                                .minimumScaleFactor(0.8)
                        }
                        .padding(5)
                        .background(Color(.systemBackground), in: RoundedRectangle(cornerRadius: 12))
                        .overlay(
                            RoundedRectangle(cornerRadius: 12)
                                .stroke(option == rule ? Color.accentColor : Color(.systemGray4),
                                        lineWidth: option == rule ? 2.5 : 1.5)
                        )
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(option.name)
                    .accessibilityHint(option.note)
                    .accessibilityAddTraits(option == rule ? [.isSelected] : [])
                }
            }
            Text(rule.note)
                .font(.app(.footnote))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            HStack(alignment: .top, spacing: 10) {
                captioned(GroupRulePicture(rule: rule), "A member sees")
                captioned(GroupRulePicture(rule: rule, asOrganiser: true), "You see")
            }
            .accessibilityHidden(true)
        }
    }

    private func captioned(_ picture: GroupRulePicture, _ caption: String) -> some View {
        VStack(spacing: 3) {
            picture
            Text(caption)
                .font(.app(.caption))
                .foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity)
    }
}

/// The rule as a small chip (picture and name), for the join sheet's heading.
struct GroupRuleChip: View {
    let rule: GroupRule

    var body: some View {
        HStack(spacing: 6) {
            GroupRulePicture(rule: rule)
                .frame(width: 44)
            Text(rule.name)
                .font(.app(.footnote, weight: .semibold))
        }
        .padding(.leading, 4)
        .padding(.trailing, 10)
        .padding(.vertical, 4)
        .background(Color(.systemGray6), in: Capsule())
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Who sees who: \(rule.name)")
    }
}
