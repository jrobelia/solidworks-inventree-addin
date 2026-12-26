using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using SwInventreeAddin.Bom;
using SwInventreeAddin.InvenTree;

namespace SwInventreeAddin.Tests.Stubs
{
    public class StubInventreeClient : IInventreeClient
    {
        public InventreePart? PartToReturn { get; set; }
        public string LastIpnRequested { get; private set; } = string.Empty;
        public int LastPushedPk { get; private set; }
        public string LastPushedRevision { get; private set; } = string.Empty;
        public string LastPushedName { get; private set; } = string.Empty;
        public string LastPushedNotes { get; private set; } = string.Empty;
        public string LastPushedDescription { get; private set; } = string.Empty;
        public Exception? ThrowOnUpdate { get; set; }
        public int LastUploadedPk { get; private set; }
        public byte[]? LastUploadedImageData { get; private set; }
        public Exception? ThrowOnUpload { get; set; }
        public Exception? ThrowOnGetPartByIpn { get; set; }

        public Task<InventreePart?> GetPartByIpnAsync(string ipn)
        {
            LastIpnRequested = ipn;
            if (ThrowOnGetPartByIpn != null) throw ThrowOnGetPartByIpn;
            return Serve(ForceAsynchronous
                ? Task.Run(() => PartToReturn)
                : Task.FromResult(PartToReturn));
        }

        public Task UpdatePartRevisionAsync(int pk, string revision)
        {
            if (ThrowOnUpdate != null) throw ThrowOnUpdate;
            LastPushedPk = pk;
            LastPushedRevision = revision;
            return Task.CompletedTask;
        }

        public Task UpdatePartNameAsync(int pk, string name)
        {
            if (ThrowOnUpdate != null) throw ThrowOnUpdate;
            LastPushedPk = pk;
            LastPushedName = name;
            return Task.CompletedTask;
        }

        public Task UpdatePartNotesAsync(int pk, string notes)
        {
            if (ThrowOnUpdate != null) throw ThrowOnUpdate;
            LastPushedPk = pk;
            LastPushedNotes = notes;
            return Task.CompletedTask;
        }

        public Task UpdatePartDescriptionAsync(int pk, string description)
        {
            if (ThrowOnUpdate != null) throw ThrowOnUpdate;
            LastPushedPk = pk;
            LastPushedDescription = description;
            return Task.CompletedTask;
        }

        public Task UploadPartImageAsync(int pk, byte[] pngData)
        {
            if (ThrowOnUpload != null) throw ThrowOnUpload;
            LastUploadedPk = pk;
            LastUploadedImageData = pngData;
            return Task.CompletedTask;
        }

        public byte[]? ThumbnailBytesToReturn { get; set; }
        public int DownloadImageCallCount { get; private set; }
        public Exception? ThrowOnDownload { get; set; }

        private readonly PendingCallSource<string, byte[]?> _downloadImageCalls
            = new PendingCallSource<string, byte[]?>();

        /// <summary>
        /// When true, DownloadImageAsync appends a <see cref="PendingCall{TRequest, TResult}"/>
        /// to <see cref="PendingDownloadImageCalls"/> and returns its incomplete task, so
        /// the test lands changes inside the download window.
        /// </summary>
        public bool DeferDownloadImage
        {
            get => _downloadImageCalls.Defer;
            set => _downloadImageCalls.Defer = value;
        }
        public List<PendingCall<string, byte[]?>> PendingDownloadImageCalls => _downloadImageCalls.Calls;

        /// <summary>
        /// When true, GetPartByIpnAsync returns a task that completes on the thread pool.
        /// This lets Create Part tests exercise the WPF UI-thread marshalling path.
        /// </summary>
        public bool ForceAsynchronous { get; set; }

        public Task<byte[]?> DownloadImageAsync(string url)
        {
            DownloadImageCallCount++;
            if (ThrowOnDownload != null) throw ThrowOnDownload;
            if (_downloadImageCalls.Capture(url) is { } deferred)
                return deferred;
            return Task.FromResult(ThumbnailBytesToReturn);
        }

        public InventreeServerInfo? ServerInfoToReturn { get; set; }
        public Exception? ThrowOnGetServerInfo { get; set; }

        public Task<InventreeServerInfo> GetServerInfoAsync()
        {
            if (ThrowOnGetServerInfo != null) throw ThrowOnGetServerInfo;
            return Task.FromResult(ServerInfoToReturn ?? new InventreeServerInfo());
        }

        // ── GetCategoriesAsync ─────────────────────────────────────────────────

        public IReadOnlyList<InventreeCategory> CategoriesToReturn { get; set; }
            = new List<InventreeCategory>();
        public int? LastGetCategoriesParentId { get; private set; }
        public bool ThrowOnGetCategories { get; set; }

        public Task<IReadOnlyList<InventreeCategory>> GetCategoriesAsync(int? parentId)
        {
            LastGetCategoriesParentId = parentId;
            if (ThrowOnGetCategories)
                throw new HttpRequestException("Stub: GetCategories failed");
            return Task.FromResult(CategoriesToReturn);
        }

        // ── CreatePartAsync ────────────────────────────────────────────────────

        public int PkToReturnOnCreate { get; set; }
        public int LastCreateCategoryPk { get; private set; }
        public string LastCreateName { get; private set; } = string.Empty;
        public bool ThrowOnCreate { get; set; }
        public Exception? ThrowOnCreateException { get; set; }

        public string LastCreateIpn { get; private set; } = string.Empty;
        public PartCreationFlags? LastCreateFlags { get; private set; }

        public Task<int> CreatePartAsync(int categoryPk, string name, string? ipn = null, PartCreationFlags? flags = null)
        {
            LastCreateCategoryPk = categoryPk;
            LastCreateName = name;
            LastCreateIpn = ipn ?? string.Empty;
            LastCreateFlags = flags;
            if (ThrowOnCreateException != null)
                throw ThrowOnCreateException;
            if (ThrowOnCreate)
                throw new HttpRequestException("Stub: CreatePart failed");
            return Task.FromResult(PkToReturnOnCreate);
        }

        // ── GetPartByPkAsync ───────────────────────────────────────────────────

        public InventreePart? PartByPkToReturn { get; set; }
        public Dictionary<int, InventreePart?> PartsByPkToReturn { get; } = new Dictionary<int, InventreePart?>();
        public int LastGetPartByPkPk { get; private set; }
        public bool ThrowOnGetPartByPk { get; set; }

        private readonly PendingCallSource<int, InventreePart?> _getPartByPkCalls
            = new PendingCallSource<int, InventreePart?>();

        /// <summary>
        /// When true, GetPartByPkAsync appends a <see cref="PendingCall{TRequest, TResult}"/>
        /// to <see cref="PendingGetPartByPkCalls"/> and returns its incomplete task, so the
        /// test controls when — and in what order — fetches complete.
        /// </summary>
        public bool DeferGetPartByPk
        {
            get => _getPartByPkCalls.Defer;
            set => _getPartByPkCalls.Defer = value;
        }
        public List<PendingCall<int, InventreePart?>> PendingGetPartByPkCalls => _getPartByPkCalls.Calls;

        // Queue successive return values for polling tests.
        // When the queue runs out, falls back to PartByPkToReturn.
        private Queue<InventreePart?> _partByPkQueue;

        public void QueuePartByPkResponses(params InventreePart?[] parts)
        {
            _partByPkQueue = new Queue<InventreePart?>(parts);
        }

        public Task<InventreePart?> GetPartByPkAsync(int pk)
        {
            LastGetPartByPkPk = pk;
            if (ThrowOnGetPartByPk)
                throw new HttpRequestException("Stub: GetPartByPk failed");
            if (_getPartByPkCalls.Capture(pk) is { } deferred)
                return Serve(deferred);
            if (PartsByPkToReturn.TryGetValue(pk, out var configured))
                return Serve(Task.FromResult(configured));
            if (_partByPkQueue != null && _partByPkQueue.Count > 0)
                return Serve(Task.FromResult(_partByPkQueue.Dequeue()));
            return Serve(Task.FromResult(PartByPkToReturn));
        }

        // ── GetPartNotesAsync ──────────────────────────────────────────────────

        /// <summary>Notes to return per part PK, overriding the served part's Notes.</summary>
        public Dictionary<int, string> NotesByPkToReturn { get; } = new Dictionary<int, string>();
        public int GetPartNotesCallCount { get; private set; }
        public Exception? ThrowOnGetPartNotes { get; set; }

        // A part's notes are those of the part record last served for that PK (a
        // legacy server's behaviour), so tests that set InventreePart.Notes need no
        // changes. Lookups keep Notes rather than clearing them as a v537 server
        // would, because fixtures share part instances; the coordinator tests that
        // use NotesByPkToReturn prove Fetch reads notes through this method.
        // Revisit if a test needs lookups without notes.
        private readonly Dictionary<int, string> _servedNotes = new Dictionary<int, string>();

        public Task<string> GetPartNotesAsync(int pk)
        {
            GetPartNotesCallCount++;
            if (ThrowOnGetPartNotes != null) throw ThrowOnGetPartNotes;
            if (NotesByPkToReturn.TryGetValue(pk, out var configured))
                return Task.FromResult(configured);
            lock (_servedNotes)
                return Task.FromResult(_servedNotes.TryGetValue(pk, out var served) ? served : string.Empty);
        }

        private void Remember(InventreePart? part)
        {
            if (part == null) return;
            lock (_servedNotes)
                _servedNotes[part.Pk] = part.Notes;
        }

        private async Task<InventreePart?> Serve(Task<InventreePart?> fetch)
        {
            var part = await fetch.ConfigureAwait(false);
            Remember(part);
            return part;
        }

        private async Task<IReadOnlyList<InventreePart>> Serve(Task<IReadOnlyList<InventreePart>> fetch)
        {
            var parts = await fetch.ConfigureAwait(false);
            foreach (var part in parts)
                Remember(part);
            return parts;
        }

        // ── BOM stubs ──────────────────────────────────────────────────────────

        public IReadOnlyList<InventreeBomLine> BomLinesToReturn { get; set; } = new List<InventreeBomLine>();
        public List<InventreeBomLine> CreatedBomLines { get; } = new List<InventreeBomLine>();
        public List<(int Pk, BomQuantity Qty, string Ref, string Note, bool Consumable, bool Optional)> UpdatedBomLines { get; }
            = new List<(int, BomQuantity, string, string, bool, bool)>();
        public IReadOnlyList<InventreePart> PartsByIpnToReturn { get; set; } = new List<InventreePart>();
        public bool ThrowOnGetBom { get; set; }
        public bool ThrowOnCreateBom { get; set; }
        public bool ThrowOnUpdateBom { get; set; }

        public Task<IReadOnlyList<InventreeBomLine>> GetBomAsync(int assemblyPk)
        {
            if (ThrowOnGetBom) throw new HttpRequestException("Stub: GetBom failed");
            return Task.FromResult(BomLinesToReturn);
        }

        public Task<int> CreateBomLineAsync(int assemblyPk, int subPartPk, BomQuantity quantity,
            string reference, string note, bool consumable, bool optional)
        {
            if (ThrowOnCreateBom) throw new HttpRequestException("Stub: CreateBomLine failed");
            var created = new InventreeBomLine
            {
                SubPartPk = subPartPk,
                Reference = reference,
                Note = note,
                Consumable = consumable,
                Optional = optional,
            };
            quantity.CopyTo(created);
            CreatedBomLines.Add(created);
            return Task.FromResult(CreatedBomLines.Count);
        }

        public Task UpdateBomLineAsync(int bomLinePk, BomQuantity quantity,
            string reference, string note, bool consumable, bool optional)
        {
            if (ThrowOnUpdateBom) throw new HttpRequestException("Stub: UpdateBomLine failed");
            UpdatedBomLines.Add((bomLinePk, quantity, reference, note, consumable, optional));
            return Task.CompletedTask;
        }

        private readonly PendingCallSource<string, IReadOnlyList<InventreePart>> _getPartsByIpnCalls
            = new PendingCallSource<string, IReadOnlyList<InventreePart>>();

        /// <summary>
        /// When true, GetPartsByIpnAsync appends a <see cref="PendingCall{TRequest, TResult}"/>
        /// to <see cref="PendingGetPartsByIpnCalls"/> and returns its incomplete task, so the
        /// test controls when — and in what order — fetches complete.
        /// </summary>
        public bool DeferGetPartsByIpn
        {
            get => _getPartsByIpnCalls.Defer;
            set => _getPartsByIpnCalls.Defer = value;
        }
        public List<PendingCall<string, IReadOnlyList<InventreePart>>> PendingGetPartsByIpnCalls
            => _getPartsByIpnCalls.Calls;

        /// <summary>When set, GetPartsByIpnAsync throws — models a network failure on the IPN fetch path.</summary>
        public Exception? ThrowOnGetPartsByIpn { get; set; }

        public Task<IReadOnlyList<InventreePart>> GetPartsByIpnAsync(string ipn)
        {
            LastIpnRequested = ipn;
            if (ThrowOnGetPartsByIpn != null) throw ThrowOnGetPartsByIpn;
            if (_getPartsByIpnCalls.Capture(ipn) is { } deferred)
                return Serve(deferred);
            // If a specific list was configured, return it.
            if (PartsByIpnToReturn.Count > 0)
                return Serve(Task.FromResult(PartsByIpnToReturn));

            // Fall back to PartToReturn so existing single-part tests need no changes.
            IReadOnlyList<InventreePart> result = PartToReturn != null
                ? new List<InventreePart> { PartToReturn }
                : new List<InventreePart>();
            return Serve(Task.FromResult(result));
        }

        // ── GetPartWebUrl ─────────────────────────────────────────────────────

        public Uri? PartWebUrlToReturn { get; set; }
        public int LastGetPartWebUrlPk { get; private set; }

        public Uri? GetPartWebUrl(int pk)
        {
            LastGetPartWebUrlPk = pk;
            return PartWebUrlToReturn;
        }
    }
}
