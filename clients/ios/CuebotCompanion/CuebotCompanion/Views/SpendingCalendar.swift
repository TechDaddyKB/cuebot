import CuebotKit
import SwiftUI

enum SpendingMode: String, Identifiable, CaseIterable {
    case since = "Since date"
    case range = "Date range"
    var id: Self { self }
}

struct TopSpendersCard: View {
    let spenders: TopSpenders
    let store: SpendingDaysStore
    @Binding var editing: SpendingMode?
    @AccessibilityFocusState private var datesFocused: Bool
    @FocusState private var keyboardFocus: Bool

    var body: some View {
        let periods = spenders.periodKeys
        let current = periods.contains(store.period) ? store.period : periods.first ?? "stream"
        let mode: SpendingMode? = store.selection.map { $0.to == nil ? .since : .range }
        Card(title: "Top spenders", systemImage: "crown") {
            Menu {
                ForEach(periods, id: \.self) { key in
                    Button {
                        store.period = key
                        store.show(nil)
                    } label: {
                        choice(Self.periodName(key), selected: mode == nil && current == key)
                    }
                }
                if spenders.canPickDays {
                    Divider()
                    ForEach(SpendingMode.allCases) { option in
                        Button { editing = option } label: {
                            choice(option.rawValue, selected: option == mode)
                        }
                    }
                }
            } label: {
                HStack {
                    Text(mode?.rawValue ?? Self.periodName(current))
                    Image(systemName: "chevron.down").font(.caption)
                }.frame(minHeight: 44)
            }
            .accessibilityLabel("Period")
            .accessibilityValue(mode?.rawValue ?? Self.periodName(current))
            .accessibilityIdentifier("spenders-period")
            if let days = store.selection, let mode {
                Button { editing = mode } label: {
                    Label(summary(days), systemImage: "calendar")
                        .multilineTextAlignment(.leading).fixedSize(horizontal: false, vertical: true)
                        .frame(minHeight: 44)
                }
                .accessibilityIdentifier("spenders-dates")
                .accessibilityFocused($datesFocused)
                .focused($keyboardFocus)
                if let report = store.report {
                    results(report.platforms, custom: true)
                } else if !store.failed {
                    ProgressView("Loading spenders…")
                }
                if store.failed {
                    Text(store.report == nil ? "Couldn't load these dates." : "Couldn't refresh.")
                    Button("Try again") { store.refresh() }.frame(minHeight: 44)
                }
            } else {
                results(spenders.periods[current] ?? [:], custom: false)
            }
        }
        .onChange(of: editing) {
            if editing == nil {
                datesFocused = true
                keyboardFocus = true
            }
        }
    }

    @ViewBuilder private func choice(_ name: String, selected: Bool) -> some View {
        if selected { Label(name, systemImage: "checkmark") } else { Text(name) }
    }

    private func summary(_ days: SpendingDays) -> String {
        guard let to = days.to else { return "Since \(days.from.label())" }
        return days.from == to ? to.label() : "\(days.from.label()) – \(to.label())"
    }

    @ViewBuilder private func results(_ boards: [String: SpenderBoard], custom: Bool) -> some View {
        let platforms = boards.keys.sorted { ($0 == "all" ? 0 : 1, $0) < ($1 == "all" ? 0 : 1, $1) }
        let selected = boards[store.platform] != nil ? store.platform : platforms.first ?? "all"
        let board = boards[selected] ?? SpenderBoard()
        if platforms.count > 1 {
            Picker("Platform", selection: Binding(get: { selected }, set: { store.platform = $0 })) {
                ForEach(platforms, id: \.self) {
                    Text($0 == "all" ? "All platforms" : $0.lowercased() == "youtube" ? "YouTube" : $0.capitalized).tag($0)
                }
            }.pickerStyle(.menu).frame(minHeight: 44)
        }
        if board.spenders.isEmpty {
            Text(custom ? "No spenders for these dates." : "No spenders for this period.").foregroundStyle(Color.cuebotMuted)
        } else {
            ForEach(board.spenders.prefix(5)) { spender in
                ViewThatFits(in: .horizontal) {
                    HStack {
                        Text("\(spender.rank)").font(.headline.monospacedDigit())
                        PlatformIcon(platform: spender.platform)
                        Text(spender.name).fixedSize()
                        Spacer()
                        Text(spender.formatted).font(.body.monospacedDigit().weight(.semibold)).fixedSize()
                    }
                    VStack(alignment: .leading) {
                        Text("\(spender.rank). \(spender.name) · \(spender.platform)")
                        Text(spender.formatted).bold()
                    }
                }.accessibilityElement(children: .combine)
            }
        }
        if !board.formattedTotal.isEmpty {
            Text("Total \(board.formattedTotal)").font(.caption).foregroundStyle(Color.cuebotMuted)
        }
    }

    static func periodName(_ key: String) -> String {
        switch key {
        case "stream": "Stream"
        case "day": "Day"
        case "week": "Week"
        case "month": "Month"
        case "year": "Year"
        case "alltime", "all": "All time"
        default: key.capitalized
        }
    }
}

struct SpendingCalendar: View {
    let mode: SpendingMode
    let store: SpendingDaysStore
    @State private var draft: SpendingDays
    @State private var editingEnd = false
    @Environment(\.dismiss) private var dismiss
    @Environment(\.verticalSizeClass) private var height
    @Environment(\.dynamicTypeSize) private var type

    init(mode: SpendingMode, store: SpendingDaysStore) {
        self.mode = mode
        self.store = store
        let week = SpendingDays.lastWeek()
        _draft = State(initialValue: mode == .range ? store.lastRange ?? week : store.lastSince ?? SpendingDays(from: week.from))
    }

    private func selection(end: Bool) -> Binding<Date> {
        Binding {
            (end ? draft.to ?? draft.from : draft.from).date()
        } set: { value in
            let day = min(SpendingDay(value), SpendingDay(.now))
            if end { draft.setTo(day) }
            else {
                draft.setFrom(day)
                editingEnd = mode == .range
            }
        }
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(spacing: 16) {
                    if height == .compact || type.isAccessibilitySize {
                        compact("From", end: false)
                        if mode == .range { compact("To", end: true) }
                    } else {
                        if let to = draft.to {
                            HStack {
                                endpoint("From", day: draft.from, end: false)
                                endpoint("To", day: to, end: true)
                            }
                        }
                        DatePicker(editingEnd ? "To" : "From", selection: selection(end: editingEnd),
                                   in: ...SpendingDay(.now).date(), displayedComponents: .date)
                            .datePickerStyle(.graphical)
                    }
                }.padding().frame(maxWidth: 520)
            }
            .frame(maxWidth: .infinity)
            .background(Color.cuebotGround)
            .environment(\.calendar, Calendar(identifier: .gregorian))
            .navigationTitle(mode.rawValue)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }.keyboardShortcut(.cancelAction)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Show") { store.show(draft); dismiss() }.keyboardShortcut(.defaultAction)
                }
            }
        }
    }

    private func compact(_ title: String, end: Bool) -> some View {
        let layout = type.isAccessibilitySize ? AnyLayout(VStackLayout(alignment: .leading)) : AnyLayout(HStackLayout())
        return layout {
            Text(title).bold().accessibilityHidden(true)
            if !type.isAccessibilitySize { Spacer() }
            DatePicker(title, selection: selection(end: end), in: ...SpendingDay(.now).date(), displayedComponents: .date)
                .labelsHidden().datePickerStyle(.compact)
                .environment(\.locale, Locale(identifier: "en_GB"))
                .frame(minHeight: 44)
        }.frame(maxWidth: .infinity, alignment: .leading)
    }

    private func endpoint(_ title: String, day: SpendingDay, end: Bool) -> some View {
        let active = editingEnd == end
        return Button { editingEnd = end } label: {
            VStack {
                HStack {
                    Text(title).font(.subheadline.bold())
                    if active { Image(systemName: "checkmark").accessibilityHidden(true) }
                }
                Text(day.label()).foregroundStyle(.primary)
            }
            .padding(8).frame(maxWidth: .infinity, minHeight: 44)
            .background(Color.cuebotCard, in: RoundedRectangle(cornerRadius: 12))
            .overlay { if active { RoundedRectangle(cornerRadius: 12).stroke(Color.accentColor, lineWidth: 2) } }
        }
        .accessibilityLabel("\(title), \(day.label())")
        .accessibilityAddTraits(active ? .isSelected : [])
    }
}
