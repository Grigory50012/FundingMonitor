using System.Text.Json;
using FundingMonitor.CoinIcons.CoinMarketCap;
using Xunit;

namespace FundingMonitor.CoinIcons.UnitTests.CoinMarketCap;

public sealed class CoinMarketCapClientTests
{
    [Fact]
    public void ReadPage_ReadsCryptoCurrencyMap()
    {
        using var document = JsonDocument.Parse("""
            {"data":{"exchangeMap":[{"id":16,"name":"Poloniex"}],"cryptoCurrencyMap":[
              {"id":1,"name":"Bitcoin","symbol":"BTC","slug":"bitcoin","rank":1,"is_active":1},
              {"id":7,"name":"No rank","symbol":"NR"},
              {"id":8,"name":"No symbol"}
            ]},"status":{"error_code":"0"}}
            """);

        var page = CoinMarketCapClient.ReadPage(document.RootElement);

        Assert.Equal([new CoinMarketCapListing(1, "BTC", "Bitcoin", 1), new CoinMarketCapListing(7, "NR", "No rank", null)], page);
    }

    [Fact]
    public void ReadPage_ErrorResponse_Throws()
    {
        using var document = JsonDocument.Parse("""
            {"status":{"error_code":"400","error_message":"\"limit\" must be greater than 1 and less than 10,000"}}
            """);

        var error = Assert.Throws<InvalidDataException>(() => CoinMarketCapClient.ReadPage(document.RootElement));
        Assert.Contains("limit", error.Message);
    }
}
