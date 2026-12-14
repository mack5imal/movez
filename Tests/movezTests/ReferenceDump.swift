import AppKit
import Foundation
import SwiftUI
@testable import movez

/// A JSON value whose objects keep their keys in the order they were added, so a struct's stored
/// properties come out in declaration order and the text is the same on every run.
indirect enum ReferenceJSON {
    case null
    case bool(Bool)
    /// The number's text exactly as it is written to the file.
    case number(String)
    case string(String)
    case array([ReferenceJSON])
    case object([(key: String, value: ReferenceJSON)])

    /// Two-space indented text with a trailing newline: the form both reference fixtures are
    /// committed in, so a re-recording diffs line by line.
    var prettyText: String {
        var output = ""
        write(to: &output, indent: "")
        return output + "\n"
    }

    /// One line, no spaces: the form sets and dictionary keys are sorted by.
    var compactText: String {
        switch self {
        case .null: return "null"
        case .bool(let value): return value ? "true" : "false"
        case .number(let text): return text
        case .string(let text): return Self.quoted(text)
        case .array(let items): return "[" + items.map(\.compactText).joined(separator: ",") + "]"
        case .object(let pairs):
            return "{" + pairs.map { Self.quoted($0.key) + ":" + $0.value.compactText }.joined(separator: ",") + "}"
        }
    }

    private func write(to output: inout String, indent: String) {
        switch self {
        case .array(let items) where !items.isEmpty:
            let inner = indent + "  "
            output += "[\n"
            for (index, item) in items.enumerated() {
                output += inner
                item.write(to: &output, indent: inner)
                output += index == items.count - 1 ? "\n" : ",\n"
            }
            output += indent + "]"
        case .object(let pairs) where !pairs.isEmpty:
            let inner = indent + "  "
            output += "{\n"
            for (index, pair) in pairs.enumerated() {
                output += inner + Self.quoted(pair.key) + ": "
                pair.value.write(to: &output, indent: inner)
                output += index == pairs.count - 1 ? "\n" : ",\n"
            }
            output += indent + "}"
        case .array:
            output += "[]"
        case .object:
            output += "{}"
        default:
            output += compactText
        }
    }

    /// Only the quote, the backslash and control characters are escaped; everything else is
    /// written as UTF-8, so the C# encoder has one rule to copy rather than a table.
    static func quoted(_ text: String) -> String {
        var output = "\""
        for scalar in text.unicodeScalars {
            switch scalar {
            case "\"": output += "\\\""
            case "\\": output += "\\\\"
            case "\n": output += "\\n"
            case "\r": output += "\\r"
            case "\t": output += "\\t"
            default:
                if scalar.value < 0x20 {
                    output += String(format: "\\u%04x", scalar.value)
                } else {
                    output.unicodeScalars.append(scalar)
                }
            }
        }
        return output + "\""
    }

    /// Byte order of the UTF-8 text, which C#'s `string.CompareOrdinal` on UTF-8 bytes matches,
    /// unlike Swift's own `<` on strings.
    static func utf8Less(_ lhs: String, _ rhs: String) -> Bool {
        lhs.utf8.lexicographicallyPrecedes(rhs.utf8)
    }
}

/// Turns any Swift value into canonical JSON by reflection, so the Windows port can be held to
/// exactly the values the Mac app computes without a hand-written encoder for every type.
///
/// The rules are written into each fixture's `format` object (see `formatDescription`), which is
/// what the C# encoder implements; change one here and that text in the same change.
struct ReferenceDump {
    enum DateStyle {
        /// Whole milliseconds since the scheduler harness's anchor, inside a timeline.
        case sinceAnchor(Date)
        /// ISO-8601 in UTC with milliseconds, everywhere else.
        case iso8601
    }

    var dateStyle: DateStyle

    /// Types that are shared files both apps load from the repository root. Writing them out in
    /// full would repeat a 174-movement library in every settings surface and tie the fixture to
    /// every library edit, when the other app reads the very same file.
    static let sharedTypes: [Any.Type] = [MovementLibrary.self, StrengthLibrary.self, HealthNotice.self]

    /// Modules whose structs, classes and enums are reflected. Anything else (Foundation, Combine,
    /// SwiftUI, AppKit) is written as opaque unless it has a rule of its own below.
    private static let reflectedModules = ["movez.", "movezTests.", "Swift."]

    static let formatDescription: ReferenceJSON = .object([
        ("encoder", .string("ReferenceDump (Tests/movezTests/ReferenceDump.swift), by Mirror reflection")),
        ("struct", .string("object of stored properties in declaration order, keyed by the Swift label")),
        ("class", .string("as a struct, superclass properties first; a class already being written further up is \"<cycle:TypeName>\"")),
        ("enum", .string("without a payload: \"caseName\"; with one: {\"case\": name, \"values\": {label or \"_0\", \"_1\"…: value}}")),
        ("optional", .string("nil is null; otherwise the wrapped value")),
        ("tuple", .string("object keyed by label, or \"_0\", \"_1\"… where unlabelled")),
        ("propertyWrapper", .string("@Published and @State are written as their wrapped value under the label without its underscore")),
        ("date", .string("in a timeline: integer milliseconds since the anchor; elsewhere ISO-8601 UTC with milliseconds")),
        ("integer", .string("decimal digits")),
        ("double", .string("Swift's description: shortest round-trip digits, \".0\" on integral values, exponent as e+16 / e-05")),
        ("color", .string("Color, NSColor and MovezColor as \"#RRGGBBAA\" in sRGB, each channel rounded from 0–1 to 0–255")),
        ("set", .string("array sorted by each element's compact JSON, ordinal on UTF-8 bytes")),
        ("dictionary", .string("object with keys sorted ordinal on UTF-8 bytes; a non-string key is its compact JSON")),
        ("array", .string("array in order")),
        ("string", .string("UTF-8; only \\\", \\\\ and control characters are escaped")),
        ("shared", .string("MovementLibrary, StrengthLibrary and HealthNotice are \"<shared:TypeName>\": "
            + "both apps load the same repo file")),
        ("opaque", .string("closures, views and types from outside movez and the Swift standard library are \"<opaque:TypeName>\"")),
        ("layout", .string("two-space indent, \": \" after a key, one value per line, trailing newline"))
    ])

    func json(_ value: Any) -> ReferenceJSON {
        var path = Set<ObjectIdentifier>()
        return encode(value, path: &path)
    }

    /// A view's own inputs: its stored properties, one level down, even though a view anywhere
    /// deeper is opaque. The mode sheets and the gallery have no state but the view itself.
    func inputs(of view: Any) -> ReferenceJSON {
        var path = Set<ObjectIdentifier>()
        return .object(fields(of: Mirror(reflecting: view), path: &path))
    }

    // MARK: - Dispatch

    private func encode(_ value: Any, path: inout Set<ObjectIdentifier>) -> ReferenceJSON {
        if let leaf = leaf(value) { return leaf }
        let mirror = Mirror(reflecting: value)
        if let container = container(mirror, path: &path) { return container }
        switch mirror.displayStyle {
        case .optional:
            guard let wrapped = mirror.children.first else { return .null }
            return encode(wrapped.value, path: &path)
        case .enum:
            guard Self.isReflected(value) else { return Self.opaque(value) }
            return enumCase(value, mirror: mirror, path: &path)
        case .struct:
            return structure(value, mirror: mirror, path: &path)
        case .class:
            return object(value, mirror: mirror, path: &path)
        default:
            return Self.opaque(value)
        }
    }

    /// A struct, unless it is a property wrapper (written as what it wraps) or a view or framework
    /// type (opaque).
    private func structure(_ value: Any, mirror: Mirror, path: inout Set<ObjectIdentifier>) -> ReferenceJSON {
        if let unwrapped = Self.unwrapPropertyWrapper(value) { return encode(unwrapped, path: &path) }
        guard Self.isReflected(value), !(value is any View) else { return Self.opaque(value) }
        return .object(fields(of: mirror, path: &path))
    }

    /// Arrays, sets, dictionaries and tuples, which are written the same whatever module they hold.
    private func container(_ mirror: Mirror, path: inout Set<ObjectIdentifier>) -> ReferenceJSON? {
        switch mirror.displayStyle {
        case .collection:
            return .array(mirror.children.map { encode($0.value, path: &path) })
        case .set:
            let items = mirror.children.map { encode($0.value, path: &path) }
            return .array(items.sorted { ReferenceJSON.utf8Less($0.compactText, $1.compactText) })
        case .dictionary:
            return dictionary(mirror, path: &path)
        case .tuple:
            return .object(mirror.children.enumerated().map { index, child in
                (Self.tupleLabel(child.label, index: index), encode(child.value, path: &path))
            })
        default:
            return nil
        }
    }

    private func object(_ value: Any, mirror: Mirror, path: inout Set<ObjectIdentifier>) -> ReferenceJSON {
        guard Self.isReflected(value), !(value is NSObject) else { return Self.opaque(value) }
        let identity = ObjectIdentifier(value as AnyObject)
        if path.contains(identity) { return .string("<cycle:\(Self.typeName(value))>") }
        path.insert(identity)
        defer { path.remove(identity) }
        var chain: [Mirror] = [mirror]
        while let parent = chain.last?.superclassMirror { chain.append(parent) }
        return .object(chain.reversed().flatMap { fields(of: $0, path: &path) })
    }

    private func fields(of mirror: Mirror, path: inout Set<ObjectIdentifier>) -> [(key: String, value: ReferenceJSON)] {
        mirror.children.enumerated().map { index, child in
            if let unwrapped = Self.unwrapPropertyWrapper(child.value) {
                return (Self.wrappedLabel(child.label, index: index), encode(unwrapped, path: &path))
            }
            return (Self.fieldLabel(child.label, index: index), encode(child.value, path: &path))
        }
    }

    private func dictionary(_ mirror: Mirror, path: inout Set<ObjectIdentifier>) -> ReferenceJSON {
        let pairs = mirror.children.map { child -> (key: String, value: ReferenceJSON) in
            let pair = Mirror(reflecting: child.value).children.map(\.value)
            guard pair.count == 2 else { return ("?", .null) }
            let key: String
            switch encode(pair[0], path: &path) {
            case .string(let text): key = text
            case let other: key = other.compactText
            }
            return (key, encode(pair[1], path: &path))
        }
        return .object(pairs.sorted { ReferenceJSON.utf8Less($0.key, $1.key) })
    }

    private func enumCase(_ value: Any, mirror: Mirror, path: inout Set<ObjectIdentifier>) -> ReferenceJSON {
        guard let payload = mirror.children.first, let name = payload.label else {
            return .string(String(describing: value))
        }
        let inner = Mirror(reflecting: payload.value)
        let values: [(key: String, value: ReferenceJSON)]
        if inner.displayStyle == .tuple {
            values = inner.children.enumerated().map { index, child in
                (Self.tupleLabel(child.label, index: index), encode(child.value, path: &path))
            }
        } else {
            values = [("_0", encode(payload.value, path: &path))]
        }
        return .object([("case", .string(name)), ("values", .object(values))])
    }

    // MARK: - Leaves

    private func leaf(_ value: Any) -> ReferenceJSON? {
        if let scalar = Self.scalar(value) { return scalar }
        switch value {
        case let date as Date: return encodeDate(date)
        case let color as MovezColor:
            return .string(Self.hex(red: color.red, green: color.green, blue: color.blue, alpha: color.alpha))
        case let color as NSColor: return Self.hex(color)
        case let color as Color: return Self.hex(NSColor(color))
        default:
            let type = type(of: value)
            if Self.sharedTypes.contains(where: { $0 == type }) { return .string("<shared:\(Self.typeName(value))>") }
            return nil
        }
    }

    private static func scalar(_ value: Any) -> ReferenceJSON? {
        switch value {
        case let bool as Bool: return .bool(bool)
        case let text as String: return .string(text)
        case let text as Substring: return .string(String(text))
        case let character as Character: return .string(String(character))
        case let double as Double: return number(double)
        case let float as CGFloat: return number(Double(float))
        case let float as Float: return double(text: "\(float)", finite: float.isFinite)
        default: return integer(value)
        }
    }

    private static func integer(_ value: Any) -> ReferenceJSON? {
        guard let int = value as? any BinaryInteger else { return nil }
        return .number(String(describing: int))
    }

    private static func number(_ double: Double) -> ReferenceJSON {
        self.double(text: "\(double)", finite: double.isFinite)
    }

    /// JSON has no infinity or NaN, so those are written as Swift spells them, in quotes.
    private static func double(text: String, finite: Bool) -> ReferenceJSON {
        finite ? .number(text) : .string(text)
    }

    private func encodeDate(_ date: Date) -> ReferenceJSON {
        switch dateStyle {
        case .sinceAnchor(let anchor):
            return .number(String(Int64((date.timeIntervalSince(anchor) * 1000).rounded())))
        case .iso8601:
            return .string(Self.isoFormatter.string(from: date))
        }
    }

    private static let isoFormatter: ISO8601DateFormatter = {
        let formatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        formatter.timeZone = TimeZone(identifier: "UTC")
        return formatter
    }()

    private static func hex(_ color: NSColor) -> ReferenceJSON {
        guard let srgb = color.usingColorSpace(.sRGB) else { return .string("<opaque:NSColor>") }
        return .string(hex(red: srgb.redComponent, green: srgb.greenComponent, blue: srgb.blueComponent, alpha: srgb.alphaComponent))
    }

    private static func hex(red: Double, green: Double, blue: Double, alpha: Double) -> String {
        let channels = [red, green, blue, alpha].map { Int((min(1, max(0, $0)) * 255).rounded()) }
        return "#" + channels.map { String(format: "%02X", $0) }.joined()
    }

    // MARK: - Names and wrappers

    private static func typeName(_ value: Any) -> String { String(describing: type(of: value)) }

    private static func opaque(_ value: Any) -> ReferenceJSON { .string("<opaque:\(typeName(value))>") }

    private static func isReflected(_ value: Any) -> Bool {
        let qualified = String(reflecting: type(of: value))
        return reflectedModules.contains { qualified.hasPrefix($0) }
    }

    /// The value inside `@Published` or `@State`. `@Published` keeps it in an enum until something
    /// subscribes, and in a subject's `currentValue` after; both are looked for.
    private static func unwrapPropertyWrapper(_ value: Any) -> Any? {
        let qualified = String(reflecting: type(of: value))
        if qualified.hasPrefix("Combine.Published<") {
            return publishedValue(Mirror(reflecting: value), depth: 0)
        }
        if qualified.hasPrefix("SwiftUI.State<") {
            return Mirror(reflecting: value).children.first { $0.label == "_value" }?.value
        }
        return nil
    }

    private static func publishedValue(_ mirror: Mirror, depth: Int) -> Any? {
        guard depth < 6 else { return nil }
        for child in mirror.children {
            if child.label == "currentValue" { return child.value }
            if child.label == "value", mirror.displayStyle == .enum { return child.value }
            if let found = publishedValue(Mirror(reflecting: child.value), depth: depth + 1) { return found }
        }
        return nil
    }

    private static func fieldLabel(_ label: String?, index: Int) -> String {
        guard let label else { return "_\(index)" }
        let lazyPrefix = "$__lazy_storage_$_"
        return label.hasPrefix(lazyPrefix) ? String(label.dropFirst(lazyPrefix.count)) : label
    }

    private static func wrappedLabel(_ label: String?, index: Int) -> String {
        let label = fieldLabel(label, index: index)
        return label.hasPrefix("_") ? String(label.dropFirst()) : label
    }

    private static func tupleLabel(_ label: String?, index: Int) -> String {
        guard let label, !label.hasPrefix(".") else { return "_\(index)" }
        return label
    }
}
