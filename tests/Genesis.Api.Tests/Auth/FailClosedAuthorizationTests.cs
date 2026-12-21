using System.Security.Claims;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Api.Tests.Auth;

public sealed class FailClosedAuthorizationTests
{
    private static readonly Guid Subject = Guid.Parse("11111111-1111-4111-8111-111111111111");

    private sealed class ThrowingReader : ICallerSnapshotReader
    {
        public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct) =>
            throw new InvalidOperationException("database down");
    }

    private sealed class CancelledReader : ICallerSnapshotReader
    {
        public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("the request was expected to be aborted");
        }
    }

    private static ServiceProvider Build(ICallerSnapshotReader? reader = null)
    {
        var builder = WebApplication.CreateBuilder();
        if (reader is not null)
        {
            builder.Services.AddSingleton(reader);
        }

        builder.AddGenesisAuthorization();
        return builder.Services.BuildServiceProvider(validateScopes: true);
    }

    // The elevated roles count only in a second-factor session, so the principals of these tests carry aal2 unless told otherwise.
    private static ClaimsPrincipal Principal(string? sub = null, string? aal = "aal2")
    {
        var claims = new List<Claim>();
        if (sub is not null)
        {
            claims.Add(new Claim("sub", sub));
        }

        if (aal is not null)
        {
            claims.Add(new Claim("aal", aal));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    // The policy runs inside a request: the caller context reads the request's principal, as in the API.
    private static async Task<bool> AllowedAsync(ServiceProvider provider, ClaimsPrincipal user, HttpContext? request = null)
    {
        await using var scope = provider.CreateAsyncScope();
        var http = request ?? new DefaultHttpContext();
        http.User = user;
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
        var service = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        return (await service.AuthorizeAsync(user, http, Policies.CalendarWrite)).Succeeded;
    }

    [Fact]
    public async Task D30ProductionReaderDeniesTheCalendarWritePolicy()
    {
        using var provider = Build();

        (await AllowedAsync(provider, Principal(Subject.ToString()))).Should().BeFalse();
    }

    [Theory]
    [InlineData("general_secretariat", true)]
    [InlineData("admin", true)]
    [InlineData("faculty_secretariat", false)]
    public async Task PolicyFollowsTheRolesFromTheReader(string role, bool expected)
    {
        using var provider = Build(new StaticSnapshotReader(role));

        (await AllowedAsync(provider, Principal(Subject.ToString()))).Should().Be(expected);
    }

    [Theory]
    [InlineData("aal1")]
    [InlineData(null)]
    public async Task ElevatedRolesDoNotCountWithoutASecondFactor(string? aal)
    {
        using var provider = Build(new StaticSnapshotReader("admin", "general_secretariat"));

        (await AllowedAsync(provider, Principal(Subject.ToString(), aal))).Should().BeFalse();
    }

    [Fact]
    public async Task D30AThrowingReaderDeniesWithoutAnException()
    {
        using var provider = Build(new ThrowingReader());

        (await AllowedAsync(provider, Principal(Subject.ToString()))).Should().BeFalse();
    }

    [Fact]
    public async Task ALookupCancelledByAnAbortedRequestDeniesWithoutAnException()
    {
        using var provider = Build(new CancelledReader());
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var request = new DefaultHttpContext { RequestAborted = aborted.Token };

        (await AllowedAsync(provider, Principal(Subject.ToString()), request)).Should().BeFalse();
    }

    [Fact]
    public async Task ThePolicyAndTheRlsContextShareOneRoleLookupPerRequest()
    {
        var reader = new StaticSnapshotReader("admin");
        using var provider = Build(reader);
        await using var scope = provider.CreateAsyncScope();
        var http = new DefaultHttpContext { User = Principal(Subject.ToString()) };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;

        (await scope.ServiceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(http.User, http, Policies.CalendarWrite)).Succeeded.Should().BeTrue();
        var rls = await scope.ServiceProvider.GetRequiredService<ICallerContext>().GetRlsContextAsync(CancellationToken.None);

        rls.Roles.Should().Equal("admin");
        reader.Calls.Should().Be(1);
    }

    [Fact]
    public async Task APrincipalOtherThanTheRequestsCallerIsDenied()
    {
        using var provider = Build(new StaticSnapshotReader("admin"));
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = Principal(Subject.ToString()) };

        var other = Principal(Guid.Parse("22222222-2222-4222-8222-222222222222").ToString());
        (await scope.ServiceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(other, Policies.CalendarWrite)).Succeeded.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task D30APrincipalWithoutAGuidSubjectIsDenied(string? sub)
    {
        using var provider = Build(new StaticSnapshotReader("admin"));

        (await AllowedAsync(provider, Principal(sub))).Should().BeFalse();
    }

    [Fact]
    public async Task CallerContextBuildsTheRlsContextAndReadsRolesOnce()
    {
        var reader = new StaticSnapshotReader("admin");
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<ICallerSnapshotReader>(reader);
        builder.AddGenesisAuthorization();
        builder.Services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = Principal(Subject.ToString()) },
        });
        using var provider = builder.Services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        var caller = scope.ServiceProvider.GetRequiredService<ICallerContext>();
        var rls = scope.ServiceProvider.GetRequiredService<IRlsContextProvider>();

        rls.Invoking(p => _ = p.Current).Should().Throw<InvalidOperationException>();

        var context = await caller.GetRlsContextAsync(CancellationToken.None);
        var again = await caller.GetRlsContextAsync(CancellationToken.None);

        again.Should().BeSameAs(context);
        reader.Calls.Should().Be(1);
        rls.Current.Should().BeSameAs(context);
        context.UserId.Should().Be(Subject);
        context.Roles.Should().Equal("admin");
        context.FacultyIds.Should().BeEmpty();
        context.Kind.Should().Be("api");
        context.Channel.Should().Be("api");
        context.ActorKind.Should().Be("user");
        context.ContextRef.Should().NotBeNull();
        context.ContextRef!.Value.Version.Should().Be(7);
        (await caller.IsInAnyRoleAsync([AppRoles.GeneralSecretariat, AppRoles.Admin], CancellationToken.None)).Should().BeTrue();
        (await caller.IsInAnyRoleAsync([AppRoles.GeneralSecretariat], CancellationToken.None)).Should().BeFalse();
        ((object)caller).Should().BeSameAs(rls);
    }

    [Fact]
    public async Task CallerContextWithNoRolesIsInNoRole()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddGenesisAuthorization();
        builder.Services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = Principal(Subject.ToString()) },
        });
        using var provider = builder.Services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        var caller = scope.ServiceProvider.GetRequiredService<ICallerContext>();

        (await caller.IsInAnyRoleAsync([AppRoles.Admin], CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public void AuthorizationSetupKeepsAnEarlierReader()
    {
        var reader = new StaticSnapshotReader();
        using var provider = Build(reader);
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<ICallerSnapshotReader>().Should().BeSameAs(reader);
    }
}
