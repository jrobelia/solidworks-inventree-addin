using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SwInventreeAddin.Bom;

namespace SwInventreeAddin.InvenTree
{
    public interface IInventreeClient
    {
        Task<InventreePart?> GetPartByIpnAsync(string ipn);
        Task UpdatePartRevisionAsync(int pk, string revision);
        Task UpdatePartNameAsync(int pk, string name);
        Task UpdatePartNotesAsync(int pk, string notes);

        /// <summary>
        /// Reads the part's notes as plain text. Part lookups do not include notes
        /// on servers that keep them as Note objects (API v537+): read them here.
        /// Throws when the notes cannot be read.
        /// </summary>
        Task<string> GetPartNotesAsync(int pk);
        Task UpdatePartDescriptionAsync(int pk, string description);
        Task UploadPartImageAsync(int pk, byte[] pngData);
        Task<byte[]?> DownloadImageAsync(string url);
        Task<InventreeServerInfo> GetServerInfoAsync();

        /// <summary>
        /// Returns the immediate children of the given category, or all top-level
        /// categories when <paramref name="parentId"/> is null.
        /// </summary>
        Task<IReadOnlyList<InventreeCategory>> GetCategoriesAsync(int? parentId);

        /// <summary>Creates a new part and returns its server-assigned PK.</summary>
        Task<int> CreatePartAsync(int categoryPk, string name, string? ipn = null, PartCreationFlags? flags = null);

        /// <summary>Fetches a single part by its primary key. Returns null when not found.</summary>
        Task<InventreePart?> GetPartByPkAsync(int pk);

        /// <summary>Returns all BOM lines for the given assembly part PK.
        /// Populates Validated, HasSubstitutes and SubstitutesOmitted from the response.</summary>
        Task<IReadOnlyList<InventreeBomLine>> GetBomAsync(int assemblyPk);

        /// <summary>Creates a new BOM line. Returns the server-assigned line PK.
        /// A cut-length <paramref name="quantity"/> writes <c>raw_amount</c> and <c>piece_count</c>
        /// and throws <see cref="System.Net.Http.HttpRequestException"/> before writing anything
        /// when the server is older than InvenTree 1.6.0, which would drop the piece count.</summary>
        Task<int> CreateBomLineAsync(int assemblyPk, int subPartPk, BomQuantity quantity,
            string reference, string note, bool consumable, bool optional);

        /// <summary>Updates Qty/Reference/Note/Consumable/Optional on an existing BOM line (PATCH).
        /// Must NOT include the substitutes field in the request body. A plain
        /// <paramref name="quantity"/> resets the piece count to 1; a cut-length one follows
        /// the same rules as <see cref="CreateBomLineAsync"/>.</summary>
        Task UpdateBomLineAsync(int bomLinePk, BomQuantity quantity,
            string reference, string note, bool consumable, bool optional);

        /// <summary>Returns ALL parts matching the given IPN. May return 0, 1, or many.
        /// Never truncates. Callers handle the multi-result case explicitly.</summary>
        Task<IReadOnlyList<InventreePart>> GetPartsByIpnAsync(string ipn);

        /// <summary>Builds the public InvenTree part detail URL for the given PK.
        /// Returns null when no server base address is configured.</summary>
        Uri? GetPartWebUrl(int pk);
    }
}
