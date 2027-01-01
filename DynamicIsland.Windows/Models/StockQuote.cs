namespace DynamicIsland.Windows.Models;

public sealed record StockQuote(string Symbol, double Price, double ChangePercent, IReadOnlyList<double> History)
{
    public StockQuote(string symbol, double price, double changePercent)
        : this(symbol, price, changePercent, []) { }
    public bool Stale { get; init; }
    public bool Up => ChangePercent >= 0;
    public string PriceText => !double.IsFinite(Price) ? "Unavailable" : Price is > 0 and < 1 ? Price.ToString("0.00######") : Price.ToString("N2");
    public string ChangeText => Stale ? "Last known" : double.IsFinite(ChangePercent) ? ChangePercent.ToString("+0.00'%';−0.00'%';0.00'%'") : "—";
}
