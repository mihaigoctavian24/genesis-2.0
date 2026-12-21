using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Availability.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>Links a teacher record to a newly provisioned user by e-mail address, in the provisioning transaction.</summary>
internal sealed class TeacherProvisioningParticipant : IUserProvisioningParticipant
{
    public async Task OnUserProvisionedAsync(IUnitOfWorkScope scope, ProvisionedUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(user);
        if (user.IsStudent)
        {
            return;
        }

        var email = user.Email.ToLowerInvariant();
        await using var context = scope.CreateDbContext<AvailabilityDbContext>();

        // ToLower() translates to lower(email), the expression of the unique index teacher_email_uk; the culture-aware
        // and StringComparison forms do not translate, and the database lower() does not depend on the thread culture.
#pragma warning disable CA1304, CA1311, CA1862
        var teacher = await context.Teachers.SingleOrDefaultAsync(t => t.Email.ToLower() == email && t.UserId == null, ct);
#pragma warning restore CA1304, CA1311, CA1862
        if (teacher is null)
        {
            return;
        }

        teacher.UserId = user.UserId;
        await context.SaveChangesAsync(ct);
    }
}
