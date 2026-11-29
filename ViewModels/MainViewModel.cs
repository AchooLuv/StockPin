namespace StockPin.ViewModels;

/// <summary>Panel state: watch list, quotes, simulated portfolio and polling.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly AppConfig _config;
    private readonly QuoteService _quotes;
    private readonly DispatcherTimer _timer;
    private bool _busy;
    private bool _paused;
    private string _statusText = "";
    private bool _hasError;
    private int _intervalSec;
    private bool _showCode;
    private bool _showIndices;

    private readonly Dictionary<string, DateTimeOffset> _heartbeats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _prevActive = new(StringComparer.Ordinal);
    private bool _forceAll = true;
    private bool _anyTrading;
    private bool _anyPremarket;
    private bool _anyWarmup;
    private bool _anyLunch;
    private int _failStreak;

    private double _usdRate = 7.10;
    private double _hkdRate = 0.92;

    private bool _hasPortfolio;
    private string _portfolioValueText = "—";
    private string _totalPlText = "—";
    private string _todayPlText = "—";
    private string _todayPctText = "—";
    private string _totalPlPctText = "";
    private string _totalPlDirection = "Flat";
    private string _todayPctDirection = "Flat";
    private string _fxTooltip = "";

    private readonly Dictionary<string, double> _sectorChanges = new(StringComparer.Ordinal);
    private DateTimeOffset _lastSectorChangeLoad = DateTimeOffset.MinValue;
    private bool _sectorsLoading;
    private bool _sectorChangesLoading;
    private bool _periodsLoading;
    private DateTime _lastPeriodAttempt;
    private readonly Dictionary<string, (double? Mtd, double? Ytd)> _periodBases = new(StringComparer.Ordinal);

    public MainViewModel(AppConfig config, QuoteService quotes, bool seedDefaults)
    {
        _config = config;
        _quotes = quotes;
        _intervalSec = config.IntervalSec;
        _showCode = config.ShowCode;
        _showIndices = config.ShowIndices;

        foreach (var item in config.Stocks)
        {
            if (string.IsNullOrWhiteSpace(item.SecId)) continue;
            AddEntry(new StockEntry(item.SecId, item.Code, item.Name, item.Market, item.Qty, item.Cost, item.Sector));
        }

        if (seedDefaults && Stocks.Count == 0)
        {
            AddEntry(new StockEntry("1.601872", "601872", "招商轮船", MarketKind.A));
            AddEntry(new StockEntry("116.00700", "00700", "腾讯控股", MarketKind.HK));
            AddEntry(new StockEntry("106.FRO", "FRO", "Frontline plc", MarketKind.US));
            Persist();
        }

        Stocks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));

        RecalcPortfolio();
        RebuildGroups();
        _ = LoadMissingSectorsAsync();
        _ = LoadPeriodChangesAsync();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_intervalSec) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
    }

    public ObservableCollection<StockEntry> Stocks { get; } = new();

    public ObservableCollection<BoardGroup> Boards { get; } = new();

    /// <summary>Flattened board+sector rows for the panel.</summary>
    public ObservableCollection<DisplayGroup> DisplayGroups { get; } = new();

    public bool IsEmpty => Stocks.Count == 0;

    public bool HasPortfolio { get => _hasPortfolio; private set => Set(ref _hasPortfolio, value); }
    public string PortfolioValueText { get => _portfolioValueText; private set => Set(ref _portfolioValueText, value); }
    public string TotalPlText { get => _totalPlText; private set => Set(ref _totalPlText, value); }
    public string TodayPlText { get => _todayPlText; private set => Set(ref _todayPlText, value); }
    public string TodayPctText { get => _todayPctText; private set => Set(ref _todayPctText, value); }
    public string TotalPlPctText { get => _totalPlPctText; private set => Set(ref _totalPlPctText, value); }
    public string TotalPlDirection { get => _totalPlDirection; private set => Set(ref _totalPlDirection, value); }
    public string TodayPctDirection { get => _todayPctDirection; private set => Set(ref _todayPctDirection, value); }
    public string FxTooltip { get => _fxTooltip; private set => Set(ref _fxTooltip, value); }

    public bool HasError { get => _hasError; private set => Set(ref _hasError, value); }
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    public bool ShowCode
    {
        get => _showCode;
        set => Set(ref _showCode, value);
    }

    public bool ShowIndices
    {
        get => _showIndices;
        set => Set(ref _showIndices, value);
    }

    public int IntervalSec
    {
        get => _intervalSec;
        set
        {
            if (Set(ref _intervalSec, value)) UpdateTimerInterval();
        }
    }

    // ------------------------------------------------------------------ stocks

    public bool AddStock(StockSearchResult result)
    {
        if (Stocks.Any(s => string.Equals(s.SecId, result.SecId, StringComparison.OrdinalIgnoreCase)))
            return false;

        var entry = new StockEntry(result.SecId, result.Code, result.Name, result.Market);
        AddEntry(entry);
        Persist();
        RecalcPortfolio();
        RebuildGroups();
        UpdateTimerInterval();
        _forceAll = true;
        _ = RefreshAsync();
        _ = LoadMissingSectorsAsync();
        _ = LoadPeriodChangesAsync();
        return true;
    }

    public void RemoveStock(StockEntry entry)
    {
        if (!Stocks.Remove(entry)) return;
        entry.PropertyChanged -= EntryChanged;
        Persist();
        RecalcPortfolio();
        RebuildGroups();
        UpdateTimerInterval();
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void MoveStock(StockEntry entry, int toIndex, bool persist = true)
    {
        int from = Stocks.IndexOf(entry);
        if (from < 0) return;
        toIndex = Math.Clamp(toIndex, 0, Stocks.Count - 1);
        if (from == toIndex) return;
        Stocks.Move(from, toIndex);
        if (!persist) return;
        Persist();
        RebuildGroups();
    }

    public void PersistOrder()
    {
        Persist();
        RebuildGroups();
    }

    public void MoveStockBy(StockEntry entry, int delta)
    {
        int from = Stocks.IndexOf(entry);
        if (from < 0) return;
        int to = Math.Clamp(from + delta, 0, Stocks.Count - 1);
        if (from == to) return;
        Stocks.Move(from, to);
        Persist();
        RebuildGroups();
    }

    public Task RefreshNowAsync()
    {
        _forceAll = true;
        return RefreshAsync();
    }

    private void RebuildGroups()
    {
        var index = Stocks.Select((s, i) => (s, i)).ToDictionary(p => p.s, p => p.i);
        var boards = Stocks.GroupBy(s => s.BoardName)
            .Select(g => new
            {
                Name = g.Key,
                Stocks = g.OrderBy(s => index[s]).ToList(),
                First = g.Min(s => index[s])
            })
            .OrderBy(g => g.First);

        Boards.Clear();
        foreach (var b in boards)
        {
            var board = new BoardGroup(b.Name);
            foreach (var item in BoardCatalog.Indices(b.Name))
                board.Indices.Add(new BoardIndex(item.Name, item.SecId));

            if (BoardCatalog.HasSectors(b.Name))
            {
                var sectors = b.Stocks.GroupBy(s => s.SectorName)
                    .Select(g => new
                    {
                        Name = g.Key,
                        Stocks = g.OrderBy(s => index[s]).ToList(),
                        First = g.Min(s => index[s])
                    })
                    .OrderBy(g => g.First);

                foreach (var sg in sectors)
                {
                    var sector = new SectorGroup(sg.Name);
                    foreach (var stock in sg.Stocks) sector.Stocks.Add(stock);
                    board.Sectors.Add(sector);
                }
            }
            else
            {
                foreach (var stock in b.Stocks) board.Stocks.Add(stock);
            }

            Boards.Add(board);
        }

        DisplayGroups.Clear();
        foreach (var board in Boards)
        {
            if (board.Sectors.Count > 0)
            {
                bool first = true;
                foreach (var sector in board.Sectors)
                {
                    DisplayGroups.Add(new DisplayGroup(board, sector, sector.Stocks, first));
                    first = false;
                }
            }
            else
            {
                DisplayGroups.Add(new DisplayGroup(board, null, board.Stocks, true));
            }
        }

        UpdateGroupChanges();
    }

    private void UpdateGroupChanges()
    {
        foreach (var board in Boards)
        {
            foreach (var sector in board.Sectors)
            {
                if (_sectorChanges.TryGetValue(sector.Name, out double sectorPct))
                {
                    sector.SetChange(sectorPct);
                    continue;
                }

                var quoted = sector.Stocks.Where(s => s.HasQuote).ToList();
                if (quoted.Count > 0) sector.SetChange(quoted.Average(s => s.ChangePct));
                else sector.ClearChange();
            }
        }
    }

    private async Task LoadMissingSectorsAsync()
    {
        if (_sectorsLoading) return;

        var missing = Stocks
            .Where(s => s.Market == MarketKind.A && string.IsNullOrWhiteSpace(s.Sector))
            .Select(s => s.SecId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (missing.Count == 0) return;

        _sectorsLoading = true;
        try
        {
            var sectors = await _quotes.FetchSectorsAsync(missing, CancellationToken.None);
            foreach (var entry in Stocks)
            {
                if (sectors.TryGetValue(entry.SecId, out var sector) &&
                    !string.IsNullOrWhiteSpace(sector) && sector != "-")
                    entry.Sector = sector;
            }
            Persist();
        }
        catch (Exception ex)
        {
            Log.Warn("sector fetch failed: " + ex.Message);
        }
        finally
        {
            _sectorsLoading = false;
            RebuildGroups();
        }
    }

    private async Task LoadSectorChangesAsync()
    {
        if (_sectorChangesLoading) return;
        _sectorChangesLoading = true;
        try
        {
            var changes = await _quotes.FetchSectorChangesAsync(CancellationToken.None);
            if (changes.Count > 0)
            {
                _sectorChanges.Clear();
                foreach (var item in changes) _sectorChanges[item.Key] = item.Value;
            }
            UpdateGroupChanges();
        }
        catch (Exception ex)
        {
            Log.Warn("sector board fetch failed: " + ex.Message);
        }
        finally
        {
            _sectorChangesLoading = false;
        }
    }

    private async Task LoadPeriodChangesAsync()
    {
        if (_periodsLoading) return;
        var missing = Stocks
            .Where(s => s.Market != MarketKind.FUT && !_periodBases.ContainsKey(s.SecId))
            .ToList();
        if (missing.Count == 0)
        {
            ApplyPeriodBases();
            return;
        }

        _periodsLoading = true;
        _lastPeriodAttempt = DateTime.UtcNow;
        try
        {
            var bases = await _quotes.FetchPeriodBasesAsync(
                    missing.Select(s => (s.SecId, s.Market)).ToList(), DateTimeOffset.Now, CancellationToken.None)
                .ConfigureAwait(true);
            foreach (var item in bases) _periodBases[item.Key] = item.Value;
            ApplyPeriodBases();
        }
        catch (Exception ex)
        {
            Log.Warn("period history fetch failed: " + ex.Message);
        }
        finally
        {
            _periodsLoading = false;
        }
    }

    private void ApplyPeriodBases()
    {
        foreach (var entry in Stocks)
        {
            if (_periodBases.TryGetValue(entry.SecId, out var bases))
                entry.SetPeriodBases(bases.Mtd, bases.Ytd);
        }
    }

    private void MaybeLoadPeriodChanges()
    {
        if (_periodsLoading) return;
        if (Stocks.Where(s => s.Market != MarketKind.FUT)
            .All(s => _periodBases.ContainsKey(s.SecId))) return;
        if (DateTime.UtcNow - _lastPeriodAttempt < TimeSpan.FromMinutes(5)) return;
        _ = LoadPeriodChangesAsync();
    }

    /// <summary>Design-preview data used by <c>--demo</c> / <c>--screenshot</c>.</summary>
    public void ApplyDemoData()
    {
        var now = DateTimeOffset.Now;
        var samples = new Dictionary<string, (double Price, double Prev, double Open, double High, double Low)>
        {
            ["1.601872"] = (17.61, 17.58, 17.60, 17.72, 17.55),
            ["116.00700"] = (393.80, 410.40, 408.20, 409.00, 391.50),
            ["106.ECO"] = (98.05, 92.91, 0, 0, 0),
            ["105.AAPL"] = (339.50, 343.00, 342.10, 344.20, 338.60),
            ["0.300750"] = (268.40, 264.10, 265.00, 270.20, 263.50),
            ["1.510300"] = (4.162, 3.960, 3.980, 4.180, 3.950),
            ["hf_OIL"] = (92.83, 91.95, 0, 93.09, 91.21),
            ["hf_CL"] = (83.09, 82.31, 0, 83.16, 81.66),
            ["nf_SC0"] = (585.90, 576.94, 586.30, 591.40, 555.50)
        };

        foreach (var entry in Stocks)
        {
            if (!samples.TryGetValue(entry.SecId, out var s)) continue;
            double pct = s.Prev > 0 ? (s.Price - s.Prev) / s.Prev * 100 : 0;
            // Deterministic preview: A/HK closed, US in pre-market, futures live.
            string session = entry.Market switch
            {
                MarketKind.US => "盘前",
                MarketKind.FUT => "",
                _ => "已收盘"
            };
            bool open = entry.Market == MarketKind.FUT;
            entry.ApplyQuote(new Quote(entry.SecId, entry.Code, entry.Name, s.Price, s.Prev, pct,
                s.Price - s.Prev, s.Open, s.High, s.Low, now, true), open, session);
        }

        var demoIndices = new Dictionary<string, (double Price, double Pct)>
        {
            ["1.000001"] = (3587.43, 0.35),
            ["0.399006"] = (2389.30, 1.12),
            ["116.HSI"] = (23477.75, -0.48),
            ["105.IXIC"] = (25164.36, -1.07),
            ["105.DJI"] = (51983.98, 0.41)
        };
        foreach (var board in Boards)
        {
            foreach (var index in board.Indices)
            {
                if (!demoIndices.TryGetValue(index.SecId, out var v)) continue;
                index.SetPrice(v.Price);
                index.SetChange(v.Pct);
            }
        }

        RecalcPortfolio();
        UpdateGroupChanges();
    }

    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        if (paused)
        {
            _timer.Stop();
        }
        else
        {
            _timer.Start();
            _ = RefreshAsync();
        }
    }

    public async Task RefreshAsync()
    {
        if (_busy) return;
        if (Stocks.Count == 0)
        {
            _anyTrading = _anyPremarket = _anyWarmup = _anyLunch = false;
            _failStreak = 0;
            UpdateTimerInterval();
            RecalcPortfolio();
            return;
        }

        _busy = true;
        try
        {
            var now = DateTimeOffset.Now;
            var markets = Stocks.Select(s => s.Market)
                .Where(m => m is MarketKind.A or MarketKind.HK or MarketKind.US or MarketKind.FUND)
                .Distinct()
                .ToList();
            var phases = new Dictionary<string, SessionPhase>(StringComparer.Ordinal);
            var active = new Dictionary<string, bool>(StringComparer.Ordinal);
            var warmup = new Dictionary<string, bool>(StringComparer.Ordinal);
            var premarket = new Dictionary<string, bool>(StringComparer.Ordinal);

            foreach (var market in markets)
            {
                var phase = MarketClock.Phase(market, now);
                phases[market] = phase;

                bool isActive = MarketClock.ShouldPoll(market, now,
                    _heartbeats.TryGetValue(market, out var hb) ? hb : null);
                bool isWarmup = isActive && phase == SessionPhase.PreOpen;

                active[market] = isActive;
                warmup[market] = isWarmup;
                premarket[market] = isActive && phase == SessionPhase.Premarket;
            }

            _anyTrading = markets.Any(m => active[m] && phases[m] == SessionPhase.Trading);
            _anyPremarket = markets.Any(m => premarket[m]);
            _anyWarmup = markets.Any(m => warmup[m]);
            _anyLunch = markets.Any(m => phases[m] == SessionPhase.Lunch);

            var futures = Stocks.Where(s => s.Market == MarketKind.FUT).ToList();
            if (futures.Count > 0)
            {
                try
                {
                    var futuresQuotes = await _quotes
                        .FetchFuturesAsync(futures.Select(s => s.SecId), CancellationToken.None)
                        .ConfigureAwait(true);
                    foreach (var entry in futures)
                    {
                        if (futuresQuotes.TryGetValue(entry.SecId, out var quote))
                            entry.ApplyQuote(quote, true, "");
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("futures fetch failed: " + ex.Message);
                }
            }

            bool force = _forceAll;
            _forceAll = false;

            // Closed markets are skipped, except for one final refresh at the close transition.
            var fetchSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (var market in markets)
            {
                bool wasActive = _prevActive.TryGetValue(market, out var prev) && prev;
                if (force || active[market] || wasActive) fetchSet.Add(market);
            }

            var stockIds = Stocks.Where(s => fetchSet.Contains(s.Market)).Select(s => s.SecId).ToList();
            var probeIds = markets.Select(MarketClock.ProbeSecId)
                .Where(p => !stockIds.Contains(p, StringComparer.Ordinal))
                .ToList();
            var boardIds = Boards.SelectMany(b => b.Indices)
                .Select(i => i.SecId)
                .Where(id => id.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            // Benchmarks are fetched on every tick, even when idle, so openings and holidays
            // are noticed quickly without polling every closed stock.
            var requestIds = stockIds.Concat(probeIds).Concat(boardIds)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var quotes = requestIds.Count > 0
                ? await _quotes.FetchQuotesAsync(requestIds, CancellationToken.None).ConfigureAwait(true)
                : new Dictionary<string, Quote>(StringComparer.Ordinal);

            if (quotes.Count == 0 && requestIds.Count > 0)
            {
                _failStreak = Math.Min(_failStreak + 1, 6);
                SetStatus("行情连接异常，正在重试…");
                return;
            }

            _failStreak = 0;

            foreach (var market in markets)
            {
                if (quotes.TryGetValue(MarketClock.ProbeSecId(market), out var probe) && probe.HasData)
                    _heartbeats[market] = probe.UpdatedAt;
            }

            foreach (var board in Boards)
            {
                foreach (var index in board.Indices)
                {
                    if (quotes.TryGetValue(index.SecId, out var quote) && quote.HasData)
                    {
                        index.SetPrice(quote.Price);
                        index.SetChange(quote.ChangePct);
                    }
                }
            }

            // Tencent only has the last US close; overlay Sina's pre-market quote during 04:00–09:30 ET.
            if (_anyPremarket)
            {
                var usIds = Stocks.Where(s => s.Market == MarketKind.US)
                    .Select(s => s.SecId)
                    .Append(MarketClock.ProbeSecId(MarketKind.US))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                var premarketQuotes = await _quotes.FetchUsPreMarketAsync(usIds, CancellationToken.None)
                    .ConfigureAwait(true);
                foreach (var item in premarketQuotes) quotes[item.Key] = item.Value;

                if (quotes.TryGetValue(MarketClock.ProbeSecId(MarketKind.US), out var usProbe) && usProbe.HasData)
                    _heartbeats[MarketKind.US] = usProbe.UpdatedAt;
            }

            if (fetchSet.Count > 0 && Stocks.Any(s => s.Qty > 0 && s.Market != MarketKind.A))
            {
                var (usd, hkd) = await _quotes.FetchRatesAsync(CancellationToken.None).ConfigureAwait(true);
                if (usd > 0) _usdRate = usd;
                if (hkd > 0) _hkdRate = hkd;
            }

            bool namesChanged = false;

            foreach (var entry in Stocks)
            {
                if (entry.Market == MarketKind.FUT) continue;

                DateTimeOffset? hb = _heartbeats.TryGetValue(entry.Market, out var stamp) ? stamp : null;
                bool trading = MarketClock.IsTrading(entry.Market, now, hb);
                string session = MarketClock.StatusText(phases[entry.Market], trading);

                if (fetchSet.Contains(entry.Market))
                {
                    if (quotes.TryGetValue(entry.SecId, out var quote))
                    {
                        if (!string.IsNullOrWhiteSpace(quote.Name) && quote.Name != entry.Name) namesChanged = true;
                        entry.ApplyQuote(quote, trading, session);
                    }
                    else
                    {
                        entry.MarkClosed(session);
                    }
                }
                else
                {
                    // Market is closed: keep the last price, only update the session label.
                    entry.SetSession(trading, session);
                }
            }

            foreach (var market in markets) _prevActive[market] = active[market];

            if (namesChanged) Persist();

            RecalcPortfolio();
            UpdateGroupChanges();
            MaybeLoadSectorChanges();
            MaybeLoadPeriodChanges();
            SetStatus("");
        }
        catch (Exception ex)
        {
            _failStreak = Math.Min(_failStreak + 1, 6);
            Log.Warn("refresh failed: " + Describe(ex));
            SetStatus("行情连接异常，正在重试…");
        }
        finally
        {
            _busy = false;
            UpdateTimerInterval();
        }
    }

    private void UpdateTimerInterval()
    {
        // Trading markets: user interval. US pre-market: at least 10s. Pre-open warm-up: 10s.
        // Lunch: 30s. Otherwise idle at 60s.
        int seconds;
        if (_anyTrading) seconds = Math.Max(1, _intervalSec);
        else if (_anyPremarket) seconds = Math.Max(10, _intervalSec);
        else if (_anyWarmup) seconds = Math.Max(10, _intervalSec);
        else if (_anyLunch) seconds = 30;
        else seconds = 60;

        // Futures are quote-only but keep the panel ticking at night when stocks are idle.
        if (Stocks.Any(s => s.Market == MarketKind.FUT)) seconds = Math.Min(seconds, 10);

        // Back off after failures instead of hammering a struggling endpoint at 1s.
        if (_failStreak > 0)
        {
            int backoff = _failStreak switch { 1 => 5, 2 => 10, 3 => 20, _ => 60 };
            seconds = Math.Max(seconds, backoff);
        }

        var interval = TimeSpan.FromSeconds(seconds);
        if (_timer.Interval != interval) _timer.Interval = interval;
        if (!_paused && !_timer.IsEnabled && Stocks.Count > 0) _timer.Start();
    }

    private void MaybeLoadSectorChanges()
    {
        var now = DateTimeOffset.Now;
        if (now - _lastSectorChangeLoad < TimeSpan.FromSeconds(60)) return;
        _lastSectorChangeLoad = now;
        _ = LoadSectorChangesAsync();
    }

    private void SetStatus(string text)
    {
        StatusText = text;
        HasError = text.Length > 0;
    }

    private static string Describe(Exception ex)
    {
        var text = ex.Message;
        for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
            text += " | " + inner.Message;
        return text;
    }

    // ------------------------------------------------------------------ portfolio

    private void RecalcPortfolio()
    {
        double marketValue = 0;
        double costValue = 0;
        double todayPl = 0;
        bool any = false;

        foreach (var s in Stocks)
        {
            // Futures and funds are quote-only.
            if (s.Market is MarketKind.FUT or MarketKind.FUND) continue;

            // A holding only counts when both quantity and cost are filled in.
            if (s.Qty <= 0 || s.Cost <= 0) continue;
            any = true;
            if (!s.HasQuote) continue;

            double fx = s.Market switch
            {
                MarketKind.HK => _hkdRate,
                MarketKind.US => _usdRate,
                _ => 1
            };

            marketValue += s.Qty * s.Price * fx;
            costValue += s.Qty * s.Cost * fx;
            todayPl += s.Qty * (s.Price - s.PrevClose) * fx;
        }

        if (!any)
        {
            HasPortfolio = false;
            return;
        }

        HasPortfolio = true;

        double totalPl = marketValue - costValue;
        double todayBase = marketValue - todayPl;
        double todayPct = todayBase > 0 ? todayPl / todayBase * 100 : 0;
        double totalPct = costValue > 0 ? totalPl / costValue * 100 : 0;

        PortfolioValueText = Money(marketValue);
        TotalPlText = SignedMoney(totalPl);
        TodayPlText = SignedMoney(todayPl);
        TodayPctText = "(" + SignedPct(todayPct) + ")";
        TotalPlPctText = "(" + SignedPct(totalPct) + ")";
        TotalPlDirection = Dir(totalPl).ToString();
        TodayPctDirection = Dir(todayPl).ToString();
        FxTooltip = $"总盈亏 {TotalPlText} {TotalPlPctText}\n今日 {TodayPlText} {TodayPctText}\n" +
                    $"按实时汇率折算人民币\nUSD/CNH {_usdRate:F4}   HKD/CNH {_hkdRate:F4}";
    }

    private static string SignedPct(double pct)
        => (pct > 0 ? "+" : "") + pct.ToString("F2", CultureInfo.InvariantCulture) + "%";

    private static PriceDirection Dir(double value) =>
        value > 0.005 ? PriceDirection.Up : value < -0.005 ? PriceDirection.Down : PriceDirection.Flat;

    private static string Money(double value)
        => "¥" + value.ToString("N2", CultureInfo.InvariantCulture);

    private static string SignedMoney(double value)
        => (value < 0 ? "-¥" : value > 0 ? "+¥" : "¥") + Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ plumbing

    private void AddEntry(StockEntry entry)
    {
        entry.PropertyChanged += EntryChanged;
        Stocks.Add(entry);
    }

    private void EntryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StockEntry.Qty) or nameof(StockEntry.Cost)
            or nameof(StockEntry.QtyText) or nameof(StockEntry.CostText))
        {
            RecalcPortfolio();
            Persist();
            return;
        }

        if (e.PropertyName == nameof(StockEntry.Sector) && !_sectorsLoading)
        {
            RebuildGroups();
            Persist();
        }
    }

    private void Persist()
    {
        _config.Stocks = Stocks.Select(s => new StockConfig
        {
            SecId = s.SecId,
            Code = s.Code,
            Name = s.Name,
            Market = s.Market,
            Qty = s.Qty,
            Cost = s.Cost,
            Sector = s.Sector
        }).ToList();

        ConfigService.ScheduleSave(_config);
    }
}
