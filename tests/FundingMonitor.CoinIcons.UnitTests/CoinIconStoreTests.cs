using System.Net;
using System.Net.Http.Headers;
using FundingMonitor.CoinIcons;
using FundingMonitor.CoinIcons.CoinMarketCap;
using FundingMonitor.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace FundingMonitor.CoinIcons.UnitTests;

public sealed class CoinIconStoreTests : IAsyncDisposable
{
    private const string Map = """
        {"data":{"cryptoCurrencyMap":[
          {"id":1,"name":"Bitcoin","symbol":"BTC","rank":1},
          {"id":2,"name":"No image","symbol":"NOIMG","rank":2}
        ]}}
        """;
    private const string UntrackedMap = """
        {"data":{"cryptoCurrencyMap":[
          {"id":3,"name":"Cognex Corp (Derivatives)","symbol":"CGNX"},
          {"id":4,"name":"Dead namesake","symbol":"BTC"}
        ]}}
        """;
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"coin-icons-{Guid.NewGuid():N}");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeCoinMarketCap _cmc = new();
    private readonly List<CoinIconStore> _stores = [];

    public async ValueTask DisposeAsync()
    {
        // Work left in the background still writes to the folder.
        await Task.WhenAll(_stores.Select(store => store.BackgroundWork));
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Icon_IsDownloadedOnceThenServedFromDisk()
    {
        var store = CreateStore();

        var first = await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        var second = await store.GetIconPathAsync("btc", AssetType.Crypto, CancellationToken.None);

        Assert.Equal(Path.Combine(_directory, "1.png"), first);
        Assert.Equal(first, second);
        Assert.Equal(Png, await File.ReadAllBytesAsync(first!, TestContext.Current.CancellationToken));
        Assert.Equal(1, _cmc.MapRequests);
        Assert.Equal(1, _cmc.ImageRequests);
    }

    [Fact]
    public async Task UntrackedAssets_AreLoadedForTradFiOnly()
    {
        var store = CreateStore();

        Assert.Equal(Path.Combine(_directory, "1.png"), await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
        // CGNX exists only among untracked assets; the fake serves no image for it, so it is asked for and missing.
        Assert.Null(await store.GetIconPathAsync("CGNX", AssetType.Stock, CancellationToken.None));
        Assert.Equal(2, _cmc.ImageRequests);
    }

    [Fact]
    public async Task BundledIcon_IsServedWithoutCoinMarketCap()
    {
        var store = CreateStore();

        var path = await store.GetIconPathAsync("STXX", AssetType.Stock, CancellationToken.None);

        Assert.True(File.Exists(path), path);
        Assert.Equal(0, _cmc.MapRequests);
        // Only TradFi: a coin under the same ticker goes to CoinMarketCap.
        Assert.Null(CoinIconStore.BundledIconPath("STXX", AssetType.Crypto));
    }

    [Theory]
    [InlineData("FLY")]
    [InlineData("STXX")]
    [InlineData("USDEX")]
    public void BundledIcons_AreCopiedToOutput(string coin)
    {
        Assert.True(File.Exists(CoinIconStore.BundledIconPath(coin, AssetType.Stock)));
    }

    [Fact]
    public async Task UnknownCoin_HasNoIconAndDownloadsNothing()
    {
        var store = CreateStore();

        Assert.Null(await store.GetIconPathAsync("NOPE", AssetType.Crypto, CancellationToken.None));
        Assert.Equal(0, _cmc.ImageRequests);
    }

    [Fact]
    public async Task MissingImage_IsAskedAgainOnlyNextDay()
    {
        var store = CreateStore();

        Assert.Null(await store.GetIconPathAsync("NOIMG", AssetType.Crypto, CancellationToken.None));
        _time.Advance(TimeSpan.FromHours(23));
        Assert.Null(await store.GetIconPathAsync("NOIMG", AssetType.Crypto, CancellationToken.None));
        Assert.Equal(1, _cmc.ImageRequests);

        _time.Advance(TimeSpan.FromHours(2));
        Assert.Null(await store.GetIconPathAsync("NOIMG", AssetType.Crypto, CancellationToken.None));
        Assert.Equal(2, _cmc.ImageRequests);
    }

    [Fact]
    public async Task Map_IsReloadedAfterADay()
    {
        var store = CreateStore();
        await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);

        _time.Advance(TimeSpan.FromHours(23));
        await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        Assert.Equal(1, _cmc.MapRequests);

        _time.Advance(TimeSpan.FromHours(2));
        await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        await store.BackgroundWork;
        Assert.Equal(2, _cmc.MapRequests);
        await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        Assert.Equal(2, _cmc.MapRequests);
    }

    [Fact]
    public async Task OldMapAndIcon_AreServedWithoutWaitingForCoinMarketCap()
    {
        await CreateStore().GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        _time.Advance(CoinIconStore.IconLifetime + TimeSpan.FromDays(1));
        _cmc.Answer = new TaskCompletionSource();

        // CoinMarketCap has not answered either request yet.
        var store = CreateStore();
        var path = await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(Path.Combine(_directory, "1.png"), path);
        var background = store.BackgroundWork;
        Assert.False(background.IsCompleted);

        _cmc.Answer.SetResult();
        await background;
        // Both are fresh now: the map was asked for twice, and so was the icon.
        Assert.Equal((2, 2), (_cmc.MapRequests, _cmc.ImageRequests));
    }

    [Fact]
    public async Task FailedDownload_IsRetriedNoSoonerThanInFiveMinutes()
    {
        var store = CreateStore();
        await store.GetIconPathAsync("NOPE", AssetType.Crypto, CancellationToken.None);
        _cmc.Down = true;

        Assert.Null(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
        Assert.Null(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
        Assert.Equal(1, _cmc.ImageRequests);

        _cmc.Down = false;
        _time.Advance(CoinIconStore.FailedDownloadRetryDelay);
        Assert.NotNull(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
    }

    [Fact]
    public async Task CacheFolderThatCannotBeWritten_CostsNoErrorAndKeepsTheMap()
    {
        // A file where the folder should be.
        await File.WriteAllTextAsync(_directory, "", TestContext.Current.CancellationToken);
        try
        {
            var store = CreateStore();
            Assert.Null(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
            // The map was loaded, only not saved: the next coin does not ask for it again.
            Assert.Null(await store.GetIconPathAsync("NOIMG", AssetType.Crypto, CancellationToken.None));
            Assert.Equal((1, 2), (_cmc.MapRequests, _cmc.ImageRequests));
        }
        finally
        {
            File.Delete(_directory);
        }
    }

    [Fact]
    public async Task UnreachableCoinMarketCap_UsesSavedMapAndCachedIcons()
    {
        await CreateStore().GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        _time.Advance(TimeSpan.FromDays(3));
        _cmc.Down = true;

        // A restarted API: nothing in memory, the saved map is old and CoinMarketCap does not answer.
        var store = CreateStore();
        var path = await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None);
        await store.BackgroundWork;

        Assert.Equal(Path.Combine(_directory, "1.png"), path);
        Assert.Equal(path, await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
    }

    [Fact]
    public async Task FailedMapLoad_IsRetriedNoSoonerThanInFiveMinutes()
    {
        _cmc.Down = true;
        var store = CreateStore();

        Assert.Null(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
        Assert.Null(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
        Assert.Equal(1, _cmc.MapRequests);

        _cmc.Down = false;
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.NotNull(await store.GetIconPathAsync("BTC", AssetType.Crypto, CancellationToken.None));
        Assert.Equal(2, _cmc.MapRequests);
    }

    private CoinIconStore CreateStore()
    {
        var store = new CoinIconStore(
            new SingleClientFactory(_cmc),
            Options.Create(new CoinIconsOptions { CacheDirectory = _directory }),
            _time,
            NullLogger<CoinIconStore>.Instance);
        _stores.Add(store);
        return store;
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FakeCoinMarketCap : HttpMessageHandler
    {
        public bool Down { get; set; }
        /// <summary>When set, no request is answered until it completes.</summary>
        public TaskCompletionSource? Answer { get; set; }
        public int MapRequests { get; private set; }
        public int ImageRequests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Answer is { } answer)
                await answer.Task;
            return Respond(request);
        }

        private HttpResponseMessage Respond(HttpRequestMessage request)
        {
            var url = request.RequestUri!.ToString();
            if (url.StartsWith(CoinMarketCapClient.MapUrl, StringComparison.Ordinal))
            {
                if (url.Contains("listing_status=untracked", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(Down ? "{}" : UntrackedMap)
                    };
                MapRequests++;
                if (Down) throw new HttpRequestException("CoinMarketCap is down");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Map) };
            }

            ImageRequests++;
            if (Down) throw new HttpRequestException("CoinMarketCap is down");
            if (url != $"{CoinMarketCapClient.ImageUrl}1.png")
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            var content = new ByteArrayContent(Png);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }
}
