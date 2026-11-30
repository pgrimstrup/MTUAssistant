namespace MTUAssistant.Services;

/// <summary>Independent trade selections per campaign within the current user circuit.</summary>
public sealed class TradingSelectionState
{
    private readonly Dictionary<string, TradingSelections> campaigns = [];

    public TradingSelections ForCampaign(string campaignKey)
    {
        if (!campaigns.TryGetValue(campaignKey, out var selections))
            campaigns[campaignKey] = selections = new TradingSelections();
        return selections;
    }
}

public sealed class TradingSelections
{
    public int BuyingTravellerId { get; set; }
    public string BuyingMode { get; set; } = "Broker";
    public int SellingTravellerId { get; set; }
    public string SellingMode { get; set; } = "Broker";
}
