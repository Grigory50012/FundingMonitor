using System.Net;
using System.Net.Sockets;
using FundingMonitor.ExchangeIntegration.Gateways;
using Xunit;
using SdkErrorType = CryptoExchange.Net.Objects.Errors.ErrorType;

namespace FundingMonitor.ExchangeIntegration.UnitTests;

public sealed class ExchangeFailureTests
{
    [Fact]
    public void NetworkError_ReasonNamesTheInnermostCause()
    {
        var exception = new ExchangeGatewayFailureException(
            ": An error occurred while sending the request.", null,
            new HttpRequestException("An error occurred while sending the request.",
                new SocketException((int)SocketError.ConnectionReset)));

        var failure = ExchangeFailure.From(exception, _ => false);

        Assert.Equal("Exchange.Network", failure.Code);
        Assert.StartsWith("An error occurred while sending the request. ", failure.Reason);
        Assert.EndsWith(new SocketException((int)SocketError.ConnectionReset).Message, failure.Reason);
        Assert.False(failure.Unexpected);
    }

    [Theory]
    [InlineData(SdkErrorType.InvalidParameter)]
    [InlineData(SdkErrorType.UnknownSymbol)]
    [InlineData(SdkErrorType.UnavailableSymbol)]
    public void RejectedSymbol_IsInvalidRequest(SdkErrorType errorType)
    {
        var exception = new ExchangeGatewayFailureException("params error: Symbol Invalid", "10001", null)
        {
            StatusCode = HttpStatusCode.OK,
            SourceErrorType = errorType
        };

        Assert.Equal("Exchange.InvalidRequest", ExchangeFailure.From(exception, _ => false).Code);
    }

    [Fact]
    public void MistakeInOurCode_IsUnexpected()
    {
        var failure = ExchangeFailure.From(new ArgumentException("Same key added twice"), _ => false);

        Assert.True(failure.Unexpected);
        Assert.Equal("Exchange.UpstreamUnavailable", failure.Code);
    }

    [Fact]
    public void InvalidJson_ReasonOmitsTheBody()
    {
        var exception = new ExchangeGatewayFailureException("Server returned invalid JSON: private-body", null, null);

        Assert.DoesNotContain("private-body", ExchangeFailure.From(exception, _ => false).Reason);
    }
}
