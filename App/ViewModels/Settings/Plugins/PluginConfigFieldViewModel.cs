using System.Collections.ObjectModel;
using System.Windows.Input;
using Lertaro.Core;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.App.Helpers;

namespace Lertaro.App.ViewModels.Settings.Plugins;

public class PluginConfigFieldViewModel : ViewModelBase
{
    private readonly Action? _onValueChanged;
    private readonly PluginConfigArrayFieldSupport _arraySupport;
    private readonly PluginConfigFieldLoadSupport _loadSupport;
    private readonly PluginConfigFieldDisplaySupport _display;
    private object? _localValueStore;

    public string PluginId { get; }
    public string PluginVersion { get; }
    public PluginConfigField SchemaField { get; }
    public UserSettings Settings { get; }
    internal Func<char>? GetTokenPrefix { get; set; }
    internal char TokenPrefix => GetTokenPrefix?.Invoke() ?? QueryTokenPrefixRules.PrefixFor(Settings);

    internal bool HasValueChangedCallback => _onValueChanged != null;
    internal PluginConfigArrayFieldSupport ArraySupport => _arraySupport;

    /// <summary>This field's trigger-collision reporting -- see PluginConfigFieldValidationSupport.</summary>
    internal PluginConfigFieldValidationSupport Validation { get; }

    // Thin delegations: the projection (and the TranslationService lookup behind it) lives in
    // PluginConfigFieldDisplaySupport. The names stay here because the field editors and Templates.xaml
    // bind them on this type.
    public string Label => _display.Label;
    public string Description => _display.Description;
    public string SearchAliases => PluginConfigFieldDisplaySupport.ResolveText(SchemaField.SearchAliasesKey);

    /// <summary>
    /// Shown in amber under a trigger-word field when another feature already answers to the same word.
    /// Two features on one word is otherwise silent: both answer to it (one keystroke, two features'
    /// rows) while the file search strips the word once, with nothing to tell the user which word to
    /// rename -- and when the shared word is a file-filter scope keyword, the first registered scope wins
    /// outright. Warned rather than blocked, because the inventory is live -- a plugin the user has not
    /// enabled yet can own the word, and a word can be deliberately shared with a feature they are about
    /// to disable.
    /// </summary>
    public string ConflictWarning
    {
        get
        {
            if (SchemaField.Validation != ConfigFieldValidation.TriggerKeyword)
                return string.Empty;

            var word = PluginSdk.Services.TriggerWord.Normalize(Value as string);
            if (word.Length == 0)
                return string.Empty;

            var other = Search.Dispatch.PluginTriggerCollisionReport.FindOtherOwner(word, PluginId);
            return other == null
                ? string.Empty
                : string.Format(PluginConfigFieldDisplaySupport.ResolveText("Settings_TriggerWordTaken"), other);
        }
    }
    public string GroupKey => SchemaField.GroupKey;
    public string GroupName => _display.GroupName;
    public ConfigFieldType FieldType => SchemaField.FieldType;
    public List<string>? Choices => _display.Choices;
    public IReadOnlyList<PluginConfigChoiceItem> ChoiceItems => _display.ChoiceItems;
    public int MaxLength => SchemaField.MaxLength > 0 ? SchemaField.MaxLength : int.MaxValue;
    public int SelectionStart => SchemaField.SelectionStart;
    public int SelectionLength => SchemaField.SelectionLength;
    public bool HasLengthLimit => SchemaField.MaxLength > 0;
    public bool IsSingleChar => SchemaField.MaxLength == 1;
    public double EditorWidth => IsSingleChar ? 48 : 180;
    public System.Windows.TextAlignment TextAlignment => IsSingleChar ? System.Windows.TextAlignment.Center : System.Windows.TextAlignment.Left;

    public void NotifyLanguageChanged()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(SearchAliases));
        OnPropertyChanged(nameof(GroupName));
        OnPropertyChanged(nameof(Choices));
        OnPropertyChanged(nameof(ChoiceItems));
    }

    public bool IsBoolean => FieldType == ConfigFieldType.Boolean;
    public bool IsText => FieldType == ConfigFieldType.Text;
    public bool IsInteger => FieldType == ConfigFieldType.Integer;
    public bool IsChoice => FieldType == ConfigFieldType.Choice;
    public bool IsArray => FieldType == ConfigFieldType.Array;
    // Object arrays (SubFields present) render as a master/detail list; scalar arrays (a plain
    // list of strings/numbers/bools) render as a single-column compact list -- neither currently
    // occurs without the other, but a plugin's schema decides which at declaration time.
    public bool IsObjectArray => IsArray && SchemaField.SubFields is { Count: > 0 };
    public bool SupportsEntryTransfer => !HasValueChangedCallback && !string.IsNullOrEmpty(PluginVersion)
        && PluginConfigEntryTransfer.IsSupported(SchemaField);
    /// <summary>Whether the host offers the "clear invalid" row action: an object array with a path
    /// child, explicitly opted in by the schema.</summary>
    public bool SupportsClearInvalid => SchemaField.AllowClearInvalid && IsObjectArray
        && SchemaField.SubFields!.Any(sf => sf.FieldType is ConfigFieldType.FilePath or ConfigFieldType.FolderPath);
    public bool CanExportEntry => SupportsEntryTransfer && SelectedArrayItem != null;
    internal byte[] ExportEntry() => _arraySupport.ExportEntry();
    internal string ImportEntry(ReadOnlyMemory<byte> json) => _arraySupport.ImportEntry(json);
    public void ClearInvalid() => _arraySupport.ClearInvalid();
    public bool IsScalarArray => IsArray && !IsObjectArray;
    public bool IsObject => FieldType == ConfigFieldType.Object;
    public bool IsGroup => FieldType == ConfigFieldType.Group;
    public bool IsStringList => FieldType == ConfigFieldType.StringList;
    public bool IsHotkey => FieldType == ConfigFieldType.Hotkey;
    public bool IsFilePath => FieldType == ConfigFieldType.FilePath;
    public bool IsFolderPath => FieldType == ConfigFieldType.FolderPath;
    public bool SupportsInlineEditing => IsText || IsInteger || IsStringList || IsFilePath || IsFolderPath;
    public bool IsCustomControl => FieldType == ConfigFieldType.CustomControl;
    public object? CustomControl => SchemaField.CustomControl;
    public bool IsButton => FieldType == ConfigFieldType.Button;
    public ICommand ButtonClickCommand { get; }
    public bool HotkeyRequireModifier => SchemaField.RequireModifier;
    public bool IsIconField => SchemaField.Key.Equals("Icon", StringComparison.OrdinalIgnoreCase);
    public bool IsSimpleField => (IsBoolean || IsText || IsInteger || IsChoice || IsStringList || IsHotkey || IsFilePath || IsFolderPath || IsButton) && !IsCustomControl;

    // Children/ArrayItems are populated on first access rather than in the constructor -- see
    // PluginConfigFieldLoadSupport for why, and for the load itself. The collections it hands back are
    // the same instances throughout, so XAML bindings stay valid across the load.
    public ObservableCollection<PluginConfigFieldViewModel> Children => _loadSupport.Children;
    public ObservableCollection<PluginConfigArrayItemViewModel> ArrayItems => _loadSupport.ArrayItems;

    /// <summary>
    /// Whether this field (or, for a container, any of its rows) holds an edit the user made since the
    /// last commit. Sorting out "was it ever shown" is the load support's job -- see its own docs for why
    /// this must not materialize an unbuilt tree.
    /// </summary>
    internal bool IsDirty => _loadSupport.IsDirty;

    /// <summary>Clears this field's own staged flag without touching its value.</summary>
    internal void ClearDirty() => _loadSupport.ClearDirty();

    /// <summary>Drops staged child/array state so the next access re-reads it from settings.</summary>
    public void ResetChildrenAndArrayItems() => _loadSupport.Reset();

    /// <summary>
    /// Whether this field's child rows are currently materialized, checked WITHOUT building them (see
    /// PluginConfigFieldLoadSupport.HasLoadedChildren for why the Children getter cannot answer this).
    /// </summary>
    internal bool HasLoadedChildren => _loadSupport.HasLoadedChildren;

    /// <summary>
    /// Whether this field's array rows are currently materialized, checked WITHOUT building them -- the
    /// twin of HasLoadedChildren, for the same reason (see PluginConfigFieldValidationSupport.Errors).
    /// </summary>
    internal bool HasLoadedArrayItems => _loadSupport.HasLoadedArrayItems;

    /// <summary>
    /// Discards staged edits and drops the rows. Used by Cancel (and any rollback), where the staged
    /// values must not survive; a later access rebuilds the rows lazily from settings.
    /// </summary>
    internal void Discard()
    {
        _localValueStore = null;
        ResetChildrenAndArrayItems();
    }

    /// <summary>
    /// Drops the rows when this field holds no staged edit, keeping them otherwise.
    /// </summary>
    /// <remarks>
    /// Used when the config tab is left. The rows are the only place staged edits live, so a field the
    /// user actually edited must keep its tree -- dropping it there would lose the edit that this whole
    /// change exists to preserve. A clean field's tree carries nothing the lazy getters cannot rebuild
    /// identically, so it is dropped to keep the "visited but untouched" plugins cheap.
    /// </remarks>
    internal void DiscardRowsIfClean()
    {
        if (IsDirty) return;
        Discard();
    }

    /// <summary>
    /// Re-materializes this field's rows when they were dropped and no edit is staged, for when the
    /// config tab is shown again.
    /// </summary>
    /// <remarks>
    /// A dropped field's bound control does not re-read the (stable) collection property, so the rows
    /// have to be rebuilt before they are shown again. A field that IS dirty is skipped: its rows were
    /// deliberately kept (see <see cref="DiscardRowsIfClean"/>), and rebuilding would recreate them from
    /// settings and throw the staged edit away -- the exact loss this change exists to prevent.
    /// </remarks>
    internal void RebuildRowsIfClean()
    {
        if (IsDirty) return;
        Reload();
    }

    /// <summary>
    /// Discards staged state AND rebuilds whatever had been loaded, for when the fields are about to be
    /// shown again (and for a rollback of a still-visible tab). <see cref="Discard"/> alone leaves the
    /// (stable) collections empty, and a control already bound to them does not re-read the property, so
    /// the rebuild has to happen before showing.
    /// </summary>
    public void Reload()
    {
        _localValueStore = null;
        _loadSupport.Reload();
        OnPropertyChanged(nameof(Value));
    }

    // The array item shown in the master/detail editor's right-hand panel.
    private PluginConfigArrayItemViewModel? _selectedArrayItem;
    public PluginConfigArrayItemViewModel? SelectedArrayItem
    {
        get => _selectedArrayItem;
        set
        {
            if (SetProperty(ref _selectedArrayItem, value)) OnPropertyChanged(nameof(CanExportEntry));
        }
    }

    public ICommand AddCommand { get; }

    /// <summary>Copies the selected array item, for entries that differ in one field.</summary>
    public ICommand DuplicateCommand { get; }

    public object? LocalValueStore
    {
        get
        {
            if (_localValueStore == null)
            {
                if (IsGroup || IsCustomControl)
                {
                    _localValueStore = null;
                }
                else if (_onValueChanged != null)
                {
                    _localValueStore = SchemaField.DefaultValue;
                }
                else if (SchemaField.GetValue != null)
                {
                    _localValueStore = ConfigValueHelper.UnpackValue(SchemaField.GetValue() ?? SchemaField.DefaultValue);
                }
                else
                {
                    _localValueStore = ConfigValueHelper.UnpackValue(Settings.GetPluginSetting(PluginId, SchemaField.Key, SchemaField.DefaultValue));
                }
            }
            return _localValueStore;
        }
        set
        {
            _localValueStore = ConfigValueHelper.UnpackValue(value);
            OnPropertyChanged(nameof(Value));
            _onValueChanged?.Invoke();
        }
    }

    public object? Value
    {
        get
        {
            if (IsObject || IsArray || IsGroup) return this;
            return IsStringList ? PluginConfigFieldDisplaySupport.SerializeStringList(LocalValueStore) : LocalValueStore;
        }
        set
        {
            if (IsStringList && value is string strVal)
                LocalValueStore = strVal.Split('\n').Select(s => s.TrimEnd('\r').Trim()).ToList();
            else
                LocalValueStore = ConfigValueHelper.ConvertValue(value, FieldType);
            // Only the public Value setter is the user-edit path (XAML two-way bindings and the clear
            // buttons); the load paths write LocalValueStore directly, so staging a value this way is
            // what marks the field (and therefore its plugin) as having something to save.
            _loadSupport.MarkDirty();
            // A staged trigger keyword changes whether it collides with the search syntax, so its warning
            // has to be re-read even though the value itself is what was just edited.
            if (SchemaField.Validation == ConfigFieldValidation.TriggerKeyword) OnPropertyChanged(nameof(TriggerKeywordError));
            // A token keyword's help text names the whole token the user would type, so it has to be
            // recomputed while they type it -- including inside an array row, which is exactly where the
            // catch-all OnPropertyChanged() below is skipped.
            if (SchemaField.Validation == ConfigFieldValidation.TokenKeyword) OnPropertyChanged(nameof(Description));
            // Same for a trigger word: what it collides with is another feature's setting, so the staged
            // value is the only thing that can have changed this row's answer.
            OnPropertyChanged(nameof(ConflictWarning));
            if (_onValueChanged == null) OnPropertyChanged();
        }
    }

    /// <summary>Why this instant-answer trigger keyword cannot be used, or null when it is fine. Thin: the
    /// rule lives in <see cref="Validation"/>, and the name stays here because Templates.xaml binds it on
    /// this type -- public, not internal, because a binding path only ever resolves public members (see the
    /// comment on SearchViewModel.Hints).</summary>
    public string? TriggerKeywordError => Validation.TriggerKeywordError;
    internal void RefreshTriggerValidation() => OnPropertyChanged(nameof(TriggerKeywordError));

    public PluginConfigFieldViewModel(string pluginId, PluginConfigField field, UserSettings settings, Action? onValueChanged = null, string pluginVersion = "")
    {
        PluginId = pluginId;
        PluginVersion = pluginVersion;
        SchemaField = field;
        Settings = settings;
        _onValueChanged = onValueChanged;
        _arraySupport = new PluginConfigArrayFieldSupport(this);
        _loadSupport = new PluginConfigFieldLoadSupport(this);
        _display = new PluginConfigFieldDisplaySupport(this);
        Validation = new PluginConfigFieldValidationSupport(this);
        AddCommand = new RelayCommand(_arraySupport.AddArrayItem);
        DuplicateCommand = new RelayCommand(_arraySupport.DuplicateArrayItem, () => SelectedArrayItem != null);
        ButtonClickCommand = new RelayCommand(() => SchemaField.OnClick?.Invoke());
        // No eager child/array build here -- see Children/ArrayItems. The constructor is now cheap, which
        // is what lets the whole plugin list be built without paying for every plugin's config tree.
    }

    public void Commit() => PluginConfigFieldCommitSupport.Commit(this);

    /// <summary>
    /// Sets the staged value without the Value setter's change notification or dirty-marking, for
    /// PluginConfigFieldCommitSupport re-serializing an Object/Array field's rows back into it.
    /// </summary>
    internal void SetRawLocalValue(object? value) => _localValueStore = value;

    /// <summary>Raises the Value notification for PluginConfigFieldCommitSupport's RequireNonEmpty fixup.</summary>
    internal void NotifyValueChanged() => OnPropertyChanged(nameof(Value));

    public void OnChildChanged()
    {
        // A child row edited inside an Object/Array container is an edit to this container, which the
        // parent plugin tracks through this field's IsDirty.
        _loadSupport.MarkDirty();
        if (IsArray) _arraySupport.SaveArrayFromChildren();
        else if (IsObject) _arraySupport.SaveObjectFromChildren();
        else _onValueChanged?.Invoke();
    }

    // Lets PluginConfigArrayFieldSupport re-serialize Children/ArrayItems back into this field's
    // stored value without exposing the raw backing field or the protected change-notification API.
    internal void CommitLocalValue(object? rawValue)
    {
        _localValueStore = rawValue;
        OnPropertyChanged(nameof(Value));
        _onValueChanged?.Invoke();
    }
}
