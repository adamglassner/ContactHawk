using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>New or edit group: name, icon, color, and for smart groups the rule that fills it, with a live count.</summary>
public sealed class GroupEditor : DialogShell
{
    private readonly ContactGroup _group;
    private readonly TextBox _name = new();
    private readonly WrapPanel _glyphs = new(), _colors = new();
    private readonly CheckBox _smart = new() { Content = "Smart group: fills itself with everyone who matches a rule" };
    private readonly ComboBox _field = new();
    private readonly TextBox _value = new();
    private readonly TextBlock _preview = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
    private readonly StackPanel _rule = new();

    public ContactGroup Result => _group;
    public bool IsNew { get; }

    public GroupEditor(ContactGroup? existing, bool smart = false)
        : base(existing == null ? (smart ? "New smart group" : "New group") : "Edit group",
               existing == null ? "Groups help you find people and email or message them together." : $"Changing {existing.Name}.",
               allowDelete: existing != null, existing == null ? "Create group" : "Save", width: 560)
    {
        IsNew = existing == null;
        _group = existing ?? new ContactGroup { RuleField = smart ? "company" : null };
        HeaderGlyph = Ic.ContactGroup;

        _name.Text = _group.Name;
        System.Windows.Automation.AutomationProperties.SetName(_name, "Group name");
        AddField("Name", _name, required: true);

        string groupName = "glyph" + Guid.NewGuid().ToString("N");
        foreach (var g in ContactGroup.Glyphs)
            _glyphs.Children.Add(new RadioButton { Style = Ui.S("ChipRadio"), GroupName = groupName, Tag = g, IsChecked = g == _group.Glyph, Content = Ui.Icon(g, 16) });
        if (_glyphs.Children.OfType<RadioButton>().All(r => r.IsChecked != true)) ((RadioButton)_glyphs.Children[0]).IsChecked = true;
        AddField("Icon", _glyphs);

        string colorGroup = "color" + Guid.NewGuid().ToString("N");
        foreach (var c in ContactGroup.Colors)
            _colors.Children.Add(new RadioButton { Style = Ui.S("ChipRadio"), GroupName = colorGroup, Tag = c, IsChecked = c == _group.Color, Content = Ui.Dot(c, 16), ToolTip = c });
        if (_colors.Children.OfType<RadioButton>().All(r => r.IsChecked != true)) ((RadioButton)_colors.Children[0]).IsChecked = true;
        AddField("Color", _colors);

        _smart.IsChecked = _group.IsSmart;
        Body.Children.Add(_smart.Also(c => c.Margin = new Thickness(0, 0, 0, 12)));

        foreach (var (key, label, _) in ContactGroup.SmartFields) _field.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        _field.SelectedIndex = Math.Max(0, Array.FindIndex(ContactGroup.SmartFields, f => f.Key == (_group.RuleField ?? "company")));
        System.Windows.Automation.AutomationProperties.SetName(_field, "Rule");
        _value.Text = _group.RuleValue ?? "";
        System.Windows.Automation.AutomationProperties.SetName(_value, "Rule value");
        _rule.Children.Add(new TextBlock { Text = "Include everyone whose…", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        _rule.Children.Add(_field.Also(f => f.Margin = new Thickness(0, 0, 0, 8)));
        _rule.Children.Add(_value.Also(v => v.Margin = new Thickness(0, 0, 0, 8)));
        _preview.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        _rule.Children.Add(_preview);
        Body.Children.Add(_rule);

        _smart.Checked += (_, _) => Update();
        _smart.Unchecked += (_, _) => Update();
        _field.SelectionChanged += (_, _) => Update();
        _value.TextChanged += (_, _) => Update();
        Update();
        Loaded += (_, _) => _name.Focus();
    }

    private string FieldKey => (_field.SelectedItem as ComboBoxItem)?.Tag as string ?? "company";

    private void Update()
    {
        bool smart = _smart.IsChecked == true;
        _rule.Visibility = smart ? Visibility.Visible : Visibility.Collapsed;
        var f = ContactGroup.SmartFields.First(x => x.Key == FieldKey);
        _value.Visibility = f.Hint.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _value.ToolTip = f.Hint.Length > 0 ? $"For example: {f.Hint}" : null;
        var test = new ContactGroup { RuleField = FieldKey, RuleValue = _value.Text };
        int n = AddressBook.Contacts.Count(test.Matches);
        _preview.Text = f.Hint.Length > 0 && _value.Text.Trim().Length == 0 ? $"Type something to match, like “{f.Hint}”." : $"{n} {(n == 1 ? "person matches" : "people match")} right now.";
    }

    /// <summary>Sets the fields from code (self-test).</summary>
    public void Fill(string name, string? ruleField = null, string? ruleValue = null)
    {
        _name.Text = name;
        _smart.IsChecked = ruleField != null;
        if (ruleField != null) _field.SelectedIndex = Array.FindIndex(ContactGroup.SmartFields, f => f.Key == ruleField);
        _value.Text = ruleValue ?? "";
    }

    public string? Validate() => TrySave();

    protected override string? TrySave()
    {
        string name = _name.Text.Trim();
        if (name.Length == 0) return "Give the group a name.";
        if (name is "All contacts" or "Favorites" or "Businesses") return $"“{name}” is already built in. Pick another name.";
        if (AddressBook.AllGroups.Any(g => g != _group && g.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
            return $"There's already a group called “{name}”.";
        bool smart = _smart.IsChecked == true;
        var f = ContactGroup.SmartFields.First(x => x.Key == FieldKey);
        if (smart && f.Hint.Length > 0 && _value.Text.Trim().Length == 0) return "Type what the rule should match.";
        if (smart && FieldKey == "birthday-month" && ContactGroup.MonthNumber(_value.Text) == 0) return "Type a month, like March.";
        if (!IsNew && _group.IsSmart != smart && !smart && _group.IsSmart)
        {
            // Turning a smart group into a normal one: keep the people it had.
            var members = AddressBook.Contacts.Where(_group.Matches).ToList();
            foreach (var c in members.Where(c => !c.Groups.Contains(_group.Id))) c.Groups.Add(_group.Id);
        }
        _group.Name = name;
        _group.Glyph = _glyphs.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? Ic.People;
        _group.Color = _colors.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? ContactGroup.Colors[0];
        _group.RuleField = smart ? FieldKey : null;
        _group.RuleValue = smart && f.Hint.Length > 0 ? _value.Text.Trim() : null;
        return null;
    }
}

/// <summary>Pick groups for one or more contacts (checkboxes).</summary>
public sealed class PickGroupsDialog : DialogShell
{
    private readonly WrapPanel _boxes = new();
    public List<string> Chosen { get; private set; } = [];

    public PickGroupsDialog(string who, IEnumerable<string> current)
        : base("Groups", $"Choose the groups for {who}.", allowDelete: false, "Save", width: 480)
    {
        HeaderGlyph = Ic.ContactGroup;
        var set = current.ToHashSet();
        foreach (var g in AddressBook.AllGroups.Where(g => !g.IsSmart).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
            _boxes.Children.Add(new CheckBox { Content = g.Name, Tag = g.Id, IsChecked = set.Contains(g.Id), Margin = new Thickness(0, 2, 18, 8) });
        if (_boxes.Children.Count == 0) _boxes.Children.Add(Ui.Text("No groups yet. Make one on the Groups page.", muted: true));
        Body.Children.Add(_boxes);
    }

    protected override string? TrySave()
    {
        Chosen = _boxes.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList();
        return null;
    }
}
