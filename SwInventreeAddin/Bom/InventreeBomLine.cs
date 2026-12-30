namespace SwInventreeAddin.Bom
{
    public class InventreeBomLine
    {
        public int Pk { get; set; }
        public int SubPartPk { get; set; }
        public string SubPartIpn { get; set; } = string.Empty;  // fetched for display
        public string SubPartRevision { get; set; } = string.Empty;  // fetched for display
        /// <summary>Amount per piece in the sub-part's units (the whole quantity when PieceCount is 1).</summary>
        public decimal Quantity { get; set; }

        /// <summary>Number of pieces (<c>piece_count</c>, InvenTree 1.6.0+); 0 when the server does not send it. Read through <see cref="BomQuantity.FromInventree"/>.</summary>
        public int PieceCount { get; set; }

        /// <summary>The per-piece amount as entered (<c>raw_amount</c>, may carry a unit such as "600mm"); empty when the server does not send it.</summary>
        public string RawAmount { get; set; } = string.Empty;
        public string Reference { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public bool Consumable { get; set; }
        public bool Optional { get; set; }
        public bool Validated { get; set; }    // read from BOM line; never written by add-in
        public bool HasSubstitutes { get; set; }    // true when substitutes array is non-empty
        // InvenTree leaves the field out when the token's user may not view BOM
        // data, so HasSubstitutes == false says nothing on such a line.
        public bool SubstitutesOmitted { get; set; }
    }
}
