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
        var pending = await RegisterUserAsync(CreateClient(), "held");
        var relay = new HeldRelay();
        await using var host = HostSendingThrough(relay);
        using var client = ClientOf(host);

        try
        {
            using var resent = await PostWithinPatienceAsync(
                client,
                "resend-confirmation-email",
                new ResendConfirmationEmailRequest(pending.Email));
            using var forgot = await PostWithinPatienceAsync(
                client,
                "forgot-password",
                new RequestPasswordResetRequest(pending.Email));

            resent.StatusCode.ShouldBe(HttpStatusCode.NoContent);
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
    public async Task AQueuedMail_IsWrittenInTheLanguageOfTheRequestThatQueuedIt()
    {
        var pending = await RegisterUserAsync(CreateClient(), "francophone");
        await Fixture.SettleMailAsync();
        Emails.Clear();

        var client = CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr");
        using var resent = await client.PostAsJsonAsync(
            $"{AuthRoute}/resend-confirmation-email",
            new ResendConfirmationEmailRequest(pending.Email),
            TestToken);

        resent.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RequireLastEmailToAsync(pending.Email)).Subject.ShouldBe(
            "Confirmez votre adresse e-mail",
            "the mail leaves from a background scope, which answers the configured English: only a " +
            "mail written in the request can carry the language the caller asked for.");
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
            string subject,
            string htmlBody,
            CancellationToken cancellationToken = default)
        {
            _reached.TrySetResult();
            await _released.Task.WaitAsync(cancellationToken);
            Interlocked.Increment(ref _delivered);
        }

        public void Release() => _released.TrySetResult();
    }
}
