using System.Net;
using System.Net.Http.Json;
using AppTemplate.Api.Features.Auth.Contracts.Requests;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Auth;

public sealed class AccountMailDeliveryTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task ResendAndForgotPassword_AnswerWhileTheRelayStillHoldsTheirMail()
    {
        var pending = await StartRegistrationAsync(CreateClient(), "held");
        var relay = new HeldRelay();
        await using var host = HostSendingThrough(relay);
        using var client = ClientOf(host);

        try
        {
            using var resent = await PostWithinPatienceAsync(
                client,
                "register/resend",
                new ResendRegistrationCodeRequest(pending.RegistrationId));
            using var forgot = await PostWithinPatienceAsync(
                client,
                "forgot-password",
                new RequestPasswordResetRequest(pending.User.Email));

            resent.StatusCode.ShouldBe(HttpStatusCode.Accepted);
            forgot.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            await relay.Reached.WaitAsync(_patience, TestToken);
            relay.Delivered.ShouldBe(0, "the answers left before the relay let a single mail through.");
        }
        finally
        {
            relay.Release();
        }
    }

    [Fact]
    public async Task AResentMail_IsWrittenInTheLanguageOfTheRegistration_NotOfTheResendNorOfTheBackground()
    {
        var francophone = CreateClient();
        francophone.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");
        var pending = await StartRegistrationAsync(francophone, "francophone");
        await Fixture.SettleMailAsync();
        Emails.Clear();

        var client = CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        using var resent = await client.PostAsJsonAsync(
            $"{AuthRoute}/register/resend",
            new ResendRegistrationCodeRequest(pending.RegistrationId),
            TestToken);

        resent.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await RequireLastEmailToAsync(pending.User.Email)).Subject.ShouldBe(
            "Votre code d'inscription",
            "a resend writes its mail in the language the registration holds, while the background scope " +
            "the mail leaves from answers the configured English.");
    }

    private WebApplicationFactory<Program> HostSendingThrough(IEmailSender relay) =>
        Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IEmailSender>(relay))));

    private static HttpClient ClientOf(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestClientAddressStartupFilter.HeaderName, "10.252.0.1");

        return client;
    }

    private static async Task<HttpResponseMessage> PostWithinPatienceAsync<TRequest>(
        HttpClient client,
        string route,
        TRequest request) =>
        await client.PostAsJsonAsync($"{AuthRoute}/{route}", request, TestToken).WaitAsync(_patience, TestToken);

    private sealed class HeldRelay : IEmailSender
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _delivered;

        public Task Reached => _reached.Task;

        public int Delivered => Volatile.Read(ref _delivered);

        public async Task SendAsync(
            string recipient,
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            _reached.TrySetResult();
            await _released.Task.WaitAsync(cancellationToken);
            Interlocked.Increment(ref _delivered);
        }

        public void Release() => _released.TrySetResult();
    }
}
