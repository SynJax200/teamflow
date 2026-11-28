using Grpc.Core;
using Grpc.Core.Interceptors;
using System.Security.Cryptography;

namespace TeamFlow.Notifications.Services;

public sealed class EmailApiKeyInterceptor(IConfiguration configuration, ILogger<EmailApiKeyInterceptor> logger) : Interceptor
{
    private readonly string _apiKey = configuration["Grpc:ApiKey"] ?? string.Empty;

    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
        where TRequest : class
        where TResponse : class
    {
        var provided = context.RequestHeaders.FirstOrDefault(x => x.Key == "x-teamflow-api-key")?.Value;
        if (string.IsNullOrWhiteSpace(_apiKey) || !CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(provided ?? string.Empty),
                System.Text.Encoding.UTF8.GetBytes(_apiKey)))
        {
            logger.LogWarning("Rejected unauthenticated gRPC email request from {Peer}", context.Peer);
            throw new RpcException(new Status(StatusCode.Unauthenticated, "A valid service API key is required."));
        }

        return continuation(request, context);
    }
}
