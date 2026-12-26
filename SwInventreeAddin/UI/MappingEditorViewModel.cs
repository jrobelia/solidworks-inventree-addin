using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using SwInventreeAddin.Config;

namespace SwInventreeAddin.UI
{
    /// <summary>
    /// Non-WPF state and validation for the Property Mapping editor.
    /// Holds a draft copy of the mapping, validates it on save, and reverts
    /// when the user cancels.
    /// </summary>
    public class MappingEditorViewModel : INotifyPropertyChanged
    {
        // ── INotifyPropertyChanged ─────────────────────────────────────────────

        public event PropertyChangedEventHandler? PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private void SetDraftString(Action<string?> setter, Func<string?> getter, string value,
                                    [CallerMemberName] string? name = null)
        {
            var valueOrEmpty = value ?? string.Empty;
            if ((getter() ?? string.Empty) == valueOrEmpty) return;
            setter(valueOrEmpty);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        // ── Dependencies and original state ────────────────────────────────────

        private readonly IPropertyMappingProvider _provider;
        private PropertyMappingConfig _original;
        private PropertyMappingConfig _draft;
        private readonly MappingResult _result;

        private string? _errorMessage;
        private string? _warningMessage;

        // ── Defaults ───────────────────────────────────────────────────────────

        private static PropertyMappingConfig DefaultConfig()
            => PropertyMappingConfig.WithDefaults();

        // ── Constructors ───────────────────────────────────────────────────────

        /// <summary>
        /// Creates a new editor for the supplied <paramref name="provider"/>.
        /// Loads the current mapping into the draft and exposes placeholders
        /// from the current add-in defaults.
        /// </summary>
        public MappingEditorViewModel(IPropertyMappingProvider provider)
        {
            _provider = provider;
            _result = _provider.GetMappingResult();
            _original = _result.Config.Clone();
            _draft = _original.Clone();
            UpdateBomAliasWarning();
        }

        // ── Bindable properties ────────────────────────────────────────────────

        public string IpnProperty
        {
            get => _draft.IpnProperty ?? string.Empty;
            set => SetDraftString(v => _draft.IpnProperty = v, () => _draft.IpnProperty, value);
        }

        public string NameProperty
        {
            get => _draft.NameProperty ?? string.Empty;
            set => SetDraftString(v => _draft.NameProperty = v, () => _draft.NameProperty, value);
        }

        public string DescriptionProperty
        {
            get => _draft.DescriptionProperty ?? string.Empty;
            set => SetDraftString(v => _draft.DescriptionProperty = v, () => _draft.DescriptionProperty, value);
        }

        public string RevisionProperty
        {
            get => _draft.RevisionProperty ?? string.Empty;
            set => SetDraftString(v => _draft.RevisionProperty = v, () => _draft.RevisionProperty, value);
        }

        public string NotesProperty
        {
            get => _draft.NotesProperty ?? string.Empty;
            set => SetDraftString(v => _draft.NotesProperty = v, () => _draft.NotesProperty, value);
        }

        public string PkProperty
        {
            get => _draft.PkProperty ?? string.Empty;
            set => SetDraftString(v => _draft.PkProperty = v, () => _draft.PkProperty, value);
        }

        public string NoteTitle
        {
            get => _draft.NoteTitle ?? string.Empty;
            set => SetDraftString(v => _draft.NoteTitle = v, () => _draft.NoteTitle, value);
        }

        public string BomColumnIpn
        {
            get => _draft.BomColumnIpn ?? string.Empty;
            set
            {
                SetDraftString(v => _draft.BomColumnIpn = v, () => _draft.BomColumnIpn, value);
                UpdateBomAliasWarning();
            }
        }

        public string BomColumnQty
        {
            get => _draft.BomColumnQty ?? string.Empty;
            set
            {
                SetDraftString(v => _draft.BomColumnQty = v, () => _draft.BomColumnQty, value);
                UpdateBomAliasWarning();
            }
        }

        public string BomColumnLength
        {
            get => _draft.BomColumnLength ?? string.Empty;
            set => SetDraftString(v => _draft.BomColumnLength = v, () => _draft.BomColumnLength, value);
        }

        public string BomColumnReference
        {
            get => _draft.BomColumnReference ?? string.Empty;
            set => SetDraftString(v => _draft.BomColumnReference = v, () => _draft.BomColumnReference, value);
        }

        public string BomColumnNote
        {
            get => _draft.BomColumnNote ?? string.Empty;
            set => SetDraftString(v => _draft.BomColumnNote = v, () => _draft.BomColumnNote, value);
        }

        public string IpnPlaceholder => DefaultConfig().IpnProperty!;
        public string NamePlaceholder => DefaultConfig().NameProperty!;
        public string DescriptionPlaceholder => DefaultConfig().DescriptionProperty!;
        public string RevisionPlaceholder => DefaultConfig().RevisionProperty!;
        public string NotesPlaceholder => DefaultConfig().NotesProperty!;
        public string PkPlaceholder => DefaultConfig().PkProperty!;
        public string NoteTitlePlaceholder => DefaultConfig().NoteTitle!;

        public string BomColumnIpnPlaceholder => DefaultConfig().BomColumnIpn!;
        public string BomColumnQtyPlaceholder => DefaultConfig().BomColumnQty!;
        public string BomColumnLengthPlaceholder => DefaultConfig().BomColumnLength!;
        public string BomColumnReferencePlaceholder => DefaultConfig().BomColumnReference!;
        public string BomColumnNotePlaceholder => DefaultConfig().BomColumnNote!;

        public string? ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                Set(ref _errorMessage, value);
                OnPropertyChanged(nameof(StatusMessage));
                OnPropertyChanged(nameof(StatusSeverity));
            }
        }

        public string? WarningMessage
        {
            get => _warningMessage;
            private set
            {
                Set(ref _warningMessage, value);
                OnPropertyChanged(nameof(StatusMessage));
                OnPropertyChanged(nameof(StatusSeverity));
            }
        }

        /// <summary>Validation status text shown in the editor status bar and tooltip.</summary>
        public string StatusMessage => _errorMessage ?? _warningMessage ?? "No validation errors.";

        /// <summary>Severity stripe colour for the editor status bar.</summary>
        public StatusSeverity StatusSeverity =>
            _errorMessage != null ? StatusSeverity.Error :
            _warningMessage != null ? StatusSeverity.Warning :
            StatusSeverity.None;

        // ── Commands ───────────────────────────────────────────────────────────

        /// <summary>
        /// Validates the draft and, if it is valid, persists it through
        /// <see cref="IPropertyMappingProvider.SaveMapping"/>.
        /// Returns <c>true</c> when the save succeeds; otherwise returns <c>false</c>
        /// and leaves the draft open for correction.
        /// </summary>
        public bool Save()
        {
            ErrorMessage = null;

            _draft.SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion;
            var draft = _draft.Normalized();

            var validationError = Validate(draft);
            if (!string.IsNullOrEmpty(validationError))
            {
                ErrorMessage = validationError;
                return false;
            }

            try
            {
                _provider.SaveMapping(draft);
                _original = draft.Clone();
                _draft = _original.Clone();
                UpdateBomAliasWarning();
                return true;
            }
            catch (Exception ex)
            {
                ErrorMessage = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Discards the draft and resets all editable fields to the on-disk
        /// values that were loaded when the editor opened.
        /// </summary>
        public void Cancel()
        {
            ErrorMessage = null;
            RevertToOriginal();
            UpdateBomAliasWarning();
        }

        // ── Validation ─────────────────────────────────────────────────────────

        private string? Validate(PropertyMappingConfig draft)
        {
            var noteTitleError = ValidateNoteTitle(draft);
            if (noteTitleError != null)
                return noteTitleError;

            var aliasError = ValidateBomAliases(draft);
            if (!string.IsNullOrEmpty(aliasError))
                return aliasError;

            var result = _provider.ValidateMapping(draft);
            if (result.Health == MappingHealth.Invalid)
                return result.MessageOrDefault;

            return null;
        }

        internal static string? ValidateNoteTitle(PropertyMappingConfig draft) =>
            draft.NoteTitle != null && draft.NoteTitle.Trim().Length > PropertyMappingConfig.MaxNoteTitleLength
                ? $"Note title must be {PropertyMappingConfig.MaxNoteTitleLength} characters or fewer."
                : null;

        internal static string? ValidateBomAliases(PropertyMappingConfig draft)
        {
            var aliases = new (string Role, string? Value)[]
            {
                ("IPN",       draft.BomColumnIpn),
                ("Qty",       draft.BomColumnQty),
                ("Length",    draft.BomColumnLength),
                ("Reference", draft.BomColumnReference),
                ("Note",      draft.BomColumnNote),
            };

            var allSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (role, value) in aliases)
            {
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                var trimmed = value!.Trim();
                if (trimmed.Length != value!.Length)
                    return $"BOM Column Alias for {role} cannot start or end with a comma or space.";

                var tokens = trimmed
                    .Split(',')
                    .Select(t => t.Trim())
                    .ToList();

                if (tokens.Any(string.IsNullOrWhiteSpace))
                    return $"BOM Column Alias for {role} contains a blank entry.";

                var seenInColumn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var token in tokens)
                {
                    if (!seenInColumn.Add(token))
                        return $"BOM Column Alias for {role} contains duplicate alias '{token}'.";

                    if (!allSeen.Add(token))
                        return $"BOM Column Alias '{token}' is used for more than one field.";
                }
            }

            return null;
        }

        // ── Warning helpers ────────────────────────────────────────────────────

        private void UpdateBomAliasWarning()
        {
            WarningMessage = BuildBomAliasWarning(_draft);
        }

        private static string? BuildBomAliasWarning(PropertyMappingConfig draft)
        {
            var missing = draft.GetMissingBomCompareAliases();
            if (missing.Count == 0) return null;

            var aliasList = string.Join(" and ", missing);
            var valueList = string.Join(" or ", missing);
            var verb = missing.Count == 1 ? "is" : "are";
            var pronoun = missing.Count == 1 ? "it is" : "they are";
            var aliasWord = missing.Count == 1 ? "Alias" : "Aliases";

            return $"The {aliasList} BOM Column {aliasWord} {verb} blank. "
                 + $"BOM Compare will not find {valueList} values until {pronoun} set.";
        }

        // ── Draft helpers ──────────────────────────────────────────────────────

        private void RevertToOriginal()
        {
            _draft = _original.Clone();
            OnPropertyChanged(string.Empty);
        }
    }
}
