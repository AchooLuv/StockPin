namespace StockPin.Core;

/// <summary>Serialized shape of one watch-list item.</summary>
public sealed class StockConfig
{
    public string SecId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Market { get; set; } = MarketKind.A;
    public int Qty { get; set; }
    public double Cost { get; set; }

    /// <summary>Sector / industry name, filled from Eastmoney and cached.</summary>
    public string Sector { get; set; } = "";
}

public static class MarketKind
{
    public const string A = "A";
    public const string HK = "HK";
    public const string US = "US";

    /// <summary>Quote-only commodity futures (Brent / WTI / Shanghai crude).</summary>
    public const string FUT = "FUT";

    /// <summary>Exchange-traded funds (ETF / LOF), quoted like stocks.</summary>
    public const string FUND = "FUND";

    public static string Tag(string market) => market switch
    {
        HK => "港",
        US => "美",
        FUT => "期",
        FUND => "基",
        _ => "A"
    };

    public static string Label(string market) => market switch
    {
        HK => "港股",
        US => "美股",
        FUT => "期货",
        FUND => "基金",
        _ => "A股"
    };

    /// <summary>Maps an Eastmoney secid prefix (f13) to our market kind.</summary>
    public static string FromSecId(string secId)
    {
        int dot = secId.IndexOf('.');
        var prefix = dot > 0 ? secId[..dot] : "";
        return prefix switch
        {
            "116" => HK,
            "105" or "106" or "107" => US,
            "102" or "112" or "113" => FUT,
            _ => A
        };
    }
}

public sealed class AppConfig
{
    public List<StockConfig> Stocks { get; set; } = new();

    /// <summary>Index into ThemeManager.Themes: 蓝调 / 深海 / 暮紫 / 雾灰. 深海 is the default.</summary>
    public int Theme { get; set; } = 1;

    /// <summary>2 = current theme order. Older configs have no such field and are migrated on load.</summary>
    public int ThemeOrder { get; set; } = 2;

    public int IntervalSec { get; set; } = 3;

    /// <summary>Panel plate opacity in percent: 0 = pure text, 100 = solid card.</summary>
    public int Backdrop { get; set; } = 70;

    public bool Locked { get; set; }
    public bool AutoStart { get; set; }
    public bool ShowCode { get; set; } = true;

    /// <summary>Show the board/index strip above each group (上证指数 / 恒生指数 / 纳指 / 道指).</summary>
    public bool ShowIndices { get; set; } = true;

    /// <summary>One-row horizontal strip instead of the vertical card. Default: vertical.</summary>
    public bool Horizontal { get; set; }

    /// <summary>Last time the GitHub release feed was checked (at most once per 24h).</summary>
    public DateTimeOffset? UpdateCheckedAt { get; set; }
    public string UpdateLatestTag { get; set; } = "";
    public string UpdateReleaseUrl { get; set; } = "";
    public string UpdateFullUrl { get; set; } = "";
    public string UpdateFullDigest { get; set; } = "";
    public string UpdateLiteUrl { get; set; } = "";
    public string UpdateLiteDigest { get; set; } = "";
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? SettingsLeft { get; set; }
    public double? SettingsTop { get; set; }
}
