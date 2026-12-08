import SwiftUI

struct CodeBoxField: View {
    @Binding var text: String
    var length: Int = 6
    var lettersOnly: Bool = false
    var autoFocus: Bool = false
    /// Pulls the real code out of pasted text before the generic "first word of the right length"
    /// guess in `sanitize`. The crew-code field passes one, because a shared message holds plenty of
    /// 8-letter words that aren't the code. Return nil to fall back to the default handling.
    var extractCode: ((String) -> String?)? = nil
    @FocusState private var isFocused: Bool

    var body: some View {
        HStack(spacing: 6) {
            ForEach(0..<length, id: \.self) { i in
                let chars = Array(text)
                let char = chars.count > i ? String(chars[i]) : ""
                let isActive = isFocused && chars.count == i
                ZStack {
                    RoundedRectangle(cornerRadius: 8)
                        .fill(Color(.tertiarySystemBackground))
                    RoundedRectangle(cornerRadius: 8)
                        .strokeBorder(
                            isActive ? Color.primary : Color(.separator),
                            lineWidth: isActive ? 3 : 1
                        )
                    Text(char)
                        .font(.title2.bold().monospaced())
                }
                .frame(width: 36, height: 44)
            }
        }
        .overlay(
            TextField("", text: $text)
                .focused($isFocused)
                .opacity(0.01)
                .keyboardType(.asciiCapable)
                .textInputAutocapitalization(.characters)
                .autocorrectionDisabled()
                .onChange(of: text) { _, new in
                    if new.count > length, let extracted = extractCode?(new) {
                        if extracted != new { text = extracted }
                        return
                    }
                    let filtered = Self.sanitize(new, length: length, lettersOnly: lettersOnly)
                    if filtered != new { text = filtered }
                }
        )
        .contentShape(Rectangle())
        .onTapGesture { isFocused = true }
        .onAppear { if autoFocus { isFocused = true } }
    }

    // Typing produces valid input incrementally, so a plain filter+truncate is enough there.
    // Pasting (e.g. a whole WhatsApp share message with the code embedded in a sentence) can
    // carry surrounding words, so look for a whole word of exactly `length` matching characters
    // rather than just taking the first matching characters in sequence. Codes are always written
    // in capitals and ordinary words aren't, so prefer a word that was already all capitals
    // ("Invite code: KMRTWX" gives KMRTWX, not INVITE). Then a hex word, as older invite codes are hex.
    private static func sanitize(_ raw: String, length: Int, lettersOnly: Bool) -> String {
        let isMatch: (Character) -> Bool = lettersOnly
            ? { ($0.isLetter && $0.isASCII) || $0.isNumber }
            : { $0.isLetter || $0.isNumber }

        let allCaps = raw.uppercased()
        if allCaps.count <= length {
            return String(allCaps.filter(isMatch).prefix(length))
        }

        let asWritten: [String] = raw.split(whereSeparator: { !isMatch($0) })
            .map { String($0) }
            .filter { $0.count == length }
        if let capitals = asWritten.first(where: { $0 == $0.uppercased() }) {
            return capitals
        }
        let words = asWritten.map { $0.uppercased() }
        let isHexDigit: (Character) -> Bool = { $0.isNumber || ("A"..."F").contains($0) }
        if let hexWord = words.first(where: { $0.allSatisfy(isHexDigit) }) {
            return hexWord
        }
        if let word = words.first {
            return word
        }
        return String(allCaps.filter(isMatch).prefix(length))
    }
}
