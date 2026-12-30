import SwiftUI

/// How often this phone sends its position while sharing, chosen each time sharing starts (see
/// .ai/plans/long-trip-mode.md). Every send keeps the phone's radio powered for several seconds afterwards, so at 15
/// seconds it hardly ever rests; at 5 minutes it rests most of the time.
enum UpdatePace: CaseIterable {
    case normal, longTrip

    var interval: TimeInterval {
        switch self {
        case .normal: 15
        case .longTrip: 5 * 60
        }
    }

    fileprivate var label: String {
        switch self {
        case .normal: "Normal"
        case .longTrip: "Long trip"
        }
    }

    fileprivate var caption: String {
        switch self {
        case .normal: "Sends your position every 15 seconds."
        case .longTrip: "Sends your position every 5 minutes, to save battery. Alerts can also be up to 5 minutes late."
        }
    }
}

/// The Normal / Long trip choice, with a line saying what it does. Shared by "Before you go" and the session's
/// "Share your location?".
struct UpdatePacePicker: View {
    @Binding var pace: UpdatePace

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Picker("Updates", selection: $pace) {
                ForEach(UpdatePace.allCases, id: \.self) { option in
                    Text(option.label).tag(option)
                }
            }
            .pickerStyle(.segmented)
            Text(pace.caption)
                .font(.app(.caption))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}
