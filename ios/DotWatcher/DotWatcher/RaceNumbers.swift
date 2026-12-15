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
        case .number: "Everyone types the number they were given, like a bib, when they join. Crew still see initials."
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
    /// The drawing's frame, with the dot in its bottom-left corner. Big enough for a 6-character number.
    var canvas = CGSize(width: 60, height: 50)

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
        .frame(width: canvas.width, height: canvas.height, alignment: .bottomLeading)
    }
}

/// A runner on the map in a group shown by number (.ai/plans/scan-and-run.md, "Race numbers on the map"): the small
/// dot exactly on their position, and their whole number on a tag up and to the right. The marker is centred on its
/// frame, so the tag's drawing sits in the top-right quarter of a frame twice its size, with the dot in the middle.
/// A stale position is drawn faded.
struct RaceNumberMapPin: View {
    let number: String
    let color: Color
    var isStale = false

    /// Room for a 6-character tag at 45°.
    private static let canvas = CGSize(width: 84, height: 72)
    /// Where `RaceNumberTag` puts the dot's centre, from its bottom-left corner.
    private static let dotInset: CGFloat = 8

    var body: some View {
        RaceNumberTag(number: number, color: color, canvas: Self.canvas)
            .frame(
                width: 2 * (Self.canvas.width - Self.dotInset),
                height: 2 * (Self.canvas.height - Self.dotInset),
                alignment: .topTrailing)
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
