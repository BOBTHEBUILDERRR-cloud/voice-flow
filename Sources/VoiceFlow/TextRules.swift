import Foundation

/// Deterministic text handling. Works with the AI cleanup off or unavailable.
enum TextRules {
    private static func replace(_ pattern: String, in s: String, with template: String) -> String {
        s.replacingOccurrences(of: pattern, with: template, options: [.regularExpression, .caseInsensitive])
    }

    static func wordCount(_ s: String) -> Int {
        var n = 0
        s.enumerateSubstrings(in: s.startIndex..., options: [.byWords, .substringNotRequired]) { _, _, _, _ in n += 1 }
        return n
    }

    private static let fillers = #"(?<![\p{L}\p{N}'’-])(?:um+|uh+|uhm+|erm+|hmm+)(?![\p{L}\p{N}'’-])[,.…]*\s*"#

    static func hasFillers(_ s: String) -> Bool {
        s.range(of: fillers, options: [.regularExpression, .caseInsensitive]) != nil
    }

    /// Spoken line breaks, fillers and stutters. These are English words, so other languages skip this.
    static func tidy(_ input: String, english: Bool) -> String {
        var s = input.trimmingCharacters(in: .whitespacesAndNewlines)
        guard english, !s.isEmpty else { return s }
        s = replace(fillers, in: s, with: "")
        s = replace(#"\b(i|the|a|an|to|and|we|but|my|of|when|if|for|with|at|this|can|what|because|your|our)(?:,?\s+\1\b)+"#, in: s, with: "$1")
        let notAfter = #"(?<!\b(?:a|an|the|this|that|our|my|your|their|his|her|each|every|one|another|whole|brand|is|with|some|any)\s)"#
        let notBefore = #"(?!\s+(?:of|for|to|item|items|in|is|was|that|with|character|characters)\b)"#
        s = replace(#"\s*"# + notAfter + #"\bnew paragraph\b"# + notBefore + #"[,.]?\s*"#, in: s, with: "\n\n")
        s = replace(#"\s*"# + notAfter + #"\bnew line\b"# + notBefore + #"[,.]?\s*"#, in: s, with: "\n")
        s = replace(#",(\n)"#, in: s, with: "$1")
        s = replace(#"[ \t]{2,}"#, in: s, with: " ")
        s = replace(#"\s+([,.?!])"#, in: s, with: "$1")
        s = s.trimmingCharacters(in: CharacterSet(charactersIn: " ,"))
        return capitalizeSentences(s)
    }

    /// "first … second … third …" becomes a numbered list. Needs at least three short items, in order.
    static func numberedList(_ s: String) -> String {
        let ordinals = ["first", "second", "third", "fourth", "fifth", "sixth"]
        var marks: [Range<String.Index>] = []
        var from = s.startIndex
        for o in ordinals {
            guard let r = s.range(of: #"(?:\band\s+)?(?:\bthe\s+)?\b"# + o + #"(?:ly)?\b[,:]?\s+"#, options: [.regularExpression, .caseInsensitive], range: from..<s.endIndex) else { break }
            marks.append(r)
            from = r.upperBound
        }
        guard marks.count >= 3 else { return s }
        let trim = CharacterSet(charactersIn: " ,.;:")
        var lines: [String] = []
        for (i, m) in marks.enumerated() {
            let end = i + 1 < marks.count ? marks[i + 1].lowerBound : s.endIndex
            let item = s[m.upperBound..<end].trimmingCharacters(in: trim)
            // A long or multi-sentence item means this is ordinary prose.
            guard !item.isEmpty, wordCount(item) <= 14, !item.contains(". ") else { return s }
            lines.append("\(i + 1). " + item.prefix(1).uppercased() + item.dropFirst())
        }
        let intro = s[..<marks[0].lowerBound].trimmingCharacters(in: trim)
        return ((intro.isEmpty ? [] : [capitalizeSentences(intro) + ":"]) + lines).joined(separator: "\n")
    }

    /// Only touches letters that begin a line or the whole text; the recogniser handles the rest.
    static func capitalizeSentences(_ s: String) -> String {
        s.components(separatedBy: "\n").map { line in
            guard let f = line.first, f.isLowercase else { return line }
            return f.uppercased() + line.dropFirst()
        }.joined(separator: "\n")
    }

    static func apply(tone: Tone, to s: String) -> String {
        switch tone {
        case .formal:
            return s
        case .casual:
            let ends = s.components(separatedBy: CharacterSet(charactersIn: ".!?")).filter { !$0.trimmingCharacters(in: .whitespaces).isEmpty }
            return ends.count <= 1 && !s.contains("\n") ? dropFinalPeriod(s) : s
        case .veryCasual:
            return dropFinalPeriod(s.lowercased())
        }
    }

    private static func dropFinalPeriod(_ s: String) -> String {
        s.hasSuffix(".") && !s.hasSuffix("..") ? String(s.dropLast()) : s
    }

    private static func bounded(_ alternatives: [String]) -> NSRegularExpression? {
        let sorted = alternatives.filter { !$0.isEmpty }.sorted { $0.count > $1.count }
        guard !sorted.isEmpty else { return nil }
        let body = sorted.map { NSRegularExpression.escapedPattern(for: $0) }.joined(separator: "|")
        return try? NSRegularExpression(pattern: #"(?<![\p{L}\p{N}])(?:"# + body + #")(?![\p{L}\p{N}])"#, options: .caseInsensitive)
    }

    /// One pass over the text, so a replacement can never trigger another one.
    private static func substitute(_ map: [(String, String)], in s: String) -> String {
        let lookup = Dictionary(map.map { ($0.0.lowercased(), $0.1) }, uniquingKeysWith: { a, _ in a })
        guard let re = bounded(map.map(\.0)) else { return s }
        let ns = NSMutableString(string: s)
        for m in re.matches(in: s, range: NSRange(location: 0, length: ns.length)).reversed() {
            let hit = ns.substring(with: m.range).lowercased()
            if let r = lookup[hit] { ns.replaceCharacters(in: m.range, with: r) }
        }
        return ns as String
    }

    static func apply(dictionary: [DictionaryEntry], to s: String) -> String {
        substitute(dictionary.flatMap { e in ([e.term] + e.heardAs).map { ($0, e.term) } }, in: s)
    }

    static func apply(snippets: [Snippet], to s: String) -> String {
        if let whole = wholeSnippet(snippets, s) { return whole }
        return substitute(snippets.map { ($0.trigger, $0.expansion) }, in: s)
    }

    /// The person said just the trigger and nothing else.
    static func wholeSnippet(_ snippets: [Snippet], _ s: String) -> String? {
        func key(_ t: String) -> String {
            t.lowercased().components(separatedBy: CharacterSet.alphanumerics.inverted).filter { !$0.isEmpty }.joined(separator: " ")
        }
        let k = key(s)
        guard !k.isEmpty else { return nil }
        return snippets.first { key($0.trigger) == k }?.expansion
    }

    /// Splits off the sentences that are complete, leaving the one still being written.
    static func finishedSentences(_ s: String, final: Bool) -> (sentences: [String], used: String) {
        var parts: [String] = []
        s.enumerateSubstrings(in: s.startIndex..., options: [.bySentences, .substringNotRequired]) { _, _, range, _ in parts.append(String(s[range])) }
        if !final, !parts.isEmpty { parts.removeLast() }
        return (parts, parts.joined())
    }

    /// Removes formatting that sounds wrong when read aloud.
    static func speakable(_ s: String) -> String {
        var t = replace(#"\[([^\]]+)\]\([^)]*\)"#, in: s, with: "$1")
        t = replace(#"https?://\S+"#, in: t, with: "link")
        t = replace(#"^\s*(?:[-•*]|#{1,6})\s+"#, in: t, with: "")
        t = replace(#"[*`_#]+"#, in: t, with: "")
        return t.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// The model sometimes shouts a word nobody shouted ("FRANCE").
    static func calmCapitals(_ s: String, from input: String, keeping: [String]) -> String {
        var out = s
        let keep = Set(keeping.flatMap { $0.split(separator: " ").map(String.init) })
        for w in Set(s.components(separatedBy: CharacterSet.letters.inverted)) where w.count >= 5 && w == w.uppercased() && w != w.lowercased() {
            if keep.contains(w) || input.contains(w) { continue }
            out = out.replacingOccurrences(of: w, with: w.capitalized)
        }
        return out
    }

    /// Catches the model answering, summarising or inventing instead of tidying.
    static func isFaithful(_ output: String, to input: String) -> Bool { problem(with: output, for: input) == nil }

    /// What's wrong with the model's version, or nil if it kept what the person said.
    static func problem(with output: String, for input: String) -> String? {
        func tokens(_ s: String) -> [String] {
            s.lowercased().replacingOccurrences(of: "’", with: "'")
                .components(separatedBy: CharacterSet.alphanumerics.union(CharacterSet(charactersIn: "'")).inverted)
                .filter { !$0.isEmpty }
        }
        let i = tokens(input), o = tokens(output)
        guard !o.isEmpty, !i.isEmpty else { return "it is empty" }
        if o.count > i.count + max(3, i.count / 5) { return "you added words" }
        if i.count >= 12, Double(o.count) < Double(i.count) * 0.35 { return "you removed too much" }
        let known = Set(i)
        // Swapping who is speaking changes the meaning even when every other word matches.
        func people(_ t: [String]) -> Set<String> {
            Set(t.map { String($0.prefix { $0 != "'" }) }).intersection(["i", "we", "you", "he", "she", "they"])
        }
        if let wrong = people(o).subtracting(people(i)).first { return "the speaker never said \"\(wrong)\", keep their point of view" }
        let said = " " + i.joined(separator: " ") + " ", kept = " " + o.joined(separator: " ") + " "
        for phrase in ["i think", "thanks", "thank you", "please"] where said.contains(" \(phrase) ") && !kept.contains(" \(phrase) ") {
            return "you left out \"\(phrase)\""
        }
        // A question that lost its question word has been answered.
        if let first = i.first(where: { !["um", "uh", "so", "and", "okay", "ok", "hey"].contains($0) }),
           ["what", "who", "when", "where", "why", "how", "which"].contains(first), !o.contains(where: { $0.hasPrefix(first) }) {
            return "you answered the question instead of tidying it"
        }
        // Dropping words is only right when the speaker was correcting themselves.
        let corrections: Set<String> = ["actually", "wait", "scratch", "sorry", "rather", "mean", "no"]
        if known.isDisjoint(with: corrections) {
            let meaningful = known.subtracting(["so", "like", "you", "know", "well", "okay", "ok", "just", "basically", "um", "uh"])
            let lost = meaningful.subtracting(o)
            if lost.count > max(2, meaningful.count / 4) { return "you left out part of the message" }
        }
        let words = o.filter { $0.rangeOfCharacter(from: .decimalDigits) == nil }
        guard !words.isEmpty else { return nil }
        let unknown = words.filter { !known.contains($0) }.count
        return unknown <= max(1, words.count / 5) ? nil : "you changed the words"
    }
}
