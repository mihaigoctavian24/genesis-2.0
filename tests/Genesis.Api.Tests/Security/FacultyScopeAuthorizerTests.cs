using System.Security.Claims;
using Genesis.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http;

namespace Genesis.Api.Tests.Security;

/// <summary>SRS-IAM-06, SRS-IAM-07 and D-22: the faculty-scope rules, role by role, on the real caller context.</summary>
public sealed class FacultyScopeAuthorizerTests
{
    private static readonly Guid UserId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid FacultyA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid FacultyB = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    private sealed class FixedReader(CallerSnapshot snapshot) : ICallerSnapshotReader
    {
        public ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct) => ValueTask.FromResult(snapshot);
    }

    private static FacultyScopeAuthorizer For(string role, Guid? faculty, string aal = "aal2", CallerState state = CallerState.Active)
    {
        var snapshot = new CallerSnapshot(UserId, state, "x@ura.example", [new ScopedRole(role, faculty, null)], [], null);
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", UserId.ToString()), new Claim("aal", aal)], "test")),
        };
        var caller = new HttpRlsContextProvider(new HttpContextAccessor { HttpContext = http }, new FixedReader(snapshot));
        return new FacultyScopeAuthorizer(caller);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheFacultySecretariatManagesItsOwnFacultyAndNoOther()
    {
        var sut = For(AppRoles.FacultySecretariat, FacultyA);

        (await sut.CanManageAsync(FacultyA, Ct)).Should().BeTrue();
        (await sut.CanManageAsync(FacultyB, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task TheFacultySecretariatReadsEveryVersionOfItsFacultyAndOnlyThePublishedOnesOfAnother()
    {
        var sut = For(AppRoles.FacultySecretariat, FacultyA);

        (await sut.CanReadDetailAsync(FacultyA, false, Ct)).Should().BeTrue();
        (await sut.CanReadDetailAsync(FacultyB, true, Ct)).Should().BeTrue();
        (await sut.CanReadDetailAsync(FacultyB, false, Ct)).Should().BeFalse();
        (await sut.CanReadAsync(FacultyB, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task TheDeanOfficeReadsItsFacultyDraftsButDoesNotManageAndSeesNoOtherDrafts()
    {
        var sut = For(AppRoles.DeanOffice, FacultyA);

        (await sut.CanReadDetailAsync(FacultyA, false, Ct)).Should().BeTrue();
        (await sut.CanManageAsync(FacultyA, Ct)).Should().BeFalse();
        (await sut.CanReadDetailAsync(FacultyB, false, Ct)).Should().BeFalse();
        (await sut.CanReadDetailAsync(FacultyB, true, Ct)).Should().BeFalse();
    }

    [Theory]
    [InlineData(AppRoles.Teacher)]
    [InlineData(AppRoles.Student)]
    public async Task TeachersAndStudentsReadNoFacultyDetail(string role)
    {
        var sut = For(role, null);

        (await sut.CanReadDetailAsync(FacultyA, false, Ct)).Should().BeFalse();
        (await sut.CanReadDetailAsync(FacultyA, true, Ct)).Should().BeFalse();
        (await sut.CanManageAsync(FacultyA, Ct)).Should().BeFalse();
    }

    [Theory]
    [InlineData(AppRoles.GeneralSecretariat)]
    [InlineData(AppRoles.Admin)]
    public async Task TheGeneralSecretariatAndTheAdministratorReadEverythingInASecondFactorSession(string role)
    {
        var sut = For(role, null);

        (await sut.CanReadDetailAsync(FacultyB, false, Ct)).Should().BeTrue();
        (await sut.CanReadAsync(FacultyA, Ct)).Should().BeTrue();
    }

    [Theory]
    [InlineData(AppRoles.GeneralSecretariat)]
    [InlineData(AppRoles.Admin)]
    public async Task WithoutASecondFactorTheElevatedRolesCountAsNoRole(string role)
    {
        var sut = For(role, null, aal: "aal1");

        (await sut.CanReadDetailAsync(FacultyB, false, Ct)).Should().BeFalse();
        (await sut.CanReadAsync(FacultyA, Ct)).Should().BeFalse();
    }

    [Theory]
    [InlineData(CallerState.Suspended)]
    [InlineData(CallerState.Deactivated)]
    public async Task AnAccountThatIsNotActiveHasNoScope(CallerState state)
    {
        var sut = For(AppRoles.FacultySecretariat, FacultyA, state: state);

        (await sut.CanManageAsync(FacultyA, Ct)).Should().BeFalse();
        (await sut.CanReadDetailAsync(FacultyA, true, Ct)).Should().BeFalse();
    }
}
