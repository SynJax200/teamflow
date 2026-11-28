using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TeamFlow.Contracts.Email;

namespace TeamFlow.Infrastructure.Notifications;

public static class NotificationServiceExtensions
{
    public static IServiceCollection AddNotificationGrpcClient(this IServiceCollection services, IConfiguration configuration)
    {
        AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
        services.AddOptions<NotificationGrpcOptions>()
            .Bind(configuration.GetSection(NotificationGrpcOptions.SectionName))
            .Validate(options => Uri.TryCreate(options.Address, UriKind.Absolute, out _), "GrpcNotifications:Address must be an absolute URI.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.ApiKey) && options.ApiKey.Length >= 32, "GrpcNotifications:ApiKey must contain at least 32 characters.")
            .Validate(options => options.TimeoutSeconds is >= 1 and <= 60, "GrpcNotifications:TimeoutSeconds must be between 1 and 60.")
            .ValidateOnStart();
        services.AddSingleton(services =>
        {
            var options = services.GetRequiredService<IOptions<NotificationGrpcOptions>>().Value;
            return GrpcChannel.ForAddress(options.Address, new GrpcChannelOptions
            {
                Credentials = ChannelCredentials.Insecure
            });
        });
        services.AddSingleton(services =>
            new EmailService.EmailServiceClient(services.GetRequiredService<GrpcChannel>()));
        services.AddScoped<IEmailSender, GrpcEmailSender>();
        return services;
    }
}
