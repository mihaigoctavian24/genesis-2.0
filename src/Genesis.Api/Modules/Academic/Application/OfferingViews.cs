using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>The mapping of offering rows to their API form and the entity tags they are served under.</summary>
internal static class OfferingViews
{
    public static OfferingInfo ToInfo(CourseOffering offering, Course course, bool isJoint) =>
        new(
            new OfferingDto(
                offering.Id,
                offering.CourseId,
                course.Code,
                course.Name,
                course.OwnerProgramId,
                offering.SemesterId,
                offering.InitiatingFacultyId,
                offering.DeliveryPeriodId,
                offering.Status,
                isJoint),
            ConcurrencyHeaders.ForRow(offering.Id, offering.Version));

    /// <summary>The tag a list carries for one offering: the row tag, and whether the offering is joint, which is not on the row.</summary>
    public static string ListTag(OfferingInfo info) => info.ETag + (info.Offering.IsJoint ? ":j" : string.Empty);
}
