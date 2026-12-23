namespace Genesis.Api.Infrastructure.ProblemDetails;

/// <summary>Stable, machine-readable error codes carried in the <c>code</c> member of problem responses.</summary>
public static class ErrorCodes
{
    public const string Unauthenticated = "auth.unauthenticated";

    public const string Forbidden = "auth.forbidden";

    public const string MalformedRequest = "request.malformed";

    /// <summary>The request body exceeds the limit of the endpoint; used with 413.</summary>
    public const string PayloadTooLarge = "request.payload_too_large";

    /// <summary>The <c>Idempotency-Key</c> was already used for a different request; used with 422.</summary>
    public const string IdempotencyKeyReused = "idempotency.key_reused";

    public const string NotFound = "resource.not_found";

    public const string RateLimitExceeded = "rate_limit.exceeded";

    /// <summary>The caller holds an elevated role and the session has no second factor; used with 403.</summary>
    public const string AuthMfaRequired = "auth.mfa_required";

    /// <summary>The account exists at the identity provider but has no application user; used with 403.</summary>
    public const string IdentityNotProvisioned = "identity.not_provisioned";

    /// <summary>The invited address is outside the institution's allowed e-mail domains; used with 422.</summary>
    public const string IdentityInvitationDomainNotAllowed = "identity.invitation.domain_not_allowed";

    /// <summary>The caller may not grant, revoke or touch this role or account; used with 403.</summary>
    public const string IdentityUserRoleNotAssignable = "identity.user.role_not_assignable";

    /// <summary>The change would leave the system without an active administrator; used with 409.</summary>
    public const string IdentityUserLastAdmin = "identity.user.last_admin";

    /// <summary>The account's status does not allow the requested change (for example reactivating an active account); used with 409.</summary>
    public const string IdentityUserInvalidTransition = "identity.user.invalid_transition";

    /// <summary>A simultaneous request kept writing the same identity rows, so this one could not complete; used with 409.</summary>
    public const string IdentityConcurrentChange = "identity.concurrent_change";

    /// <summary>The invitation is no longer pending and cannot be revoked; used with 409.</summary>
    public const string IdentityInvitationNotPending = "identity.invitation.not_pending";

    public const string Unexpected = "platform.unexpected";

    public const string CommitmentOverlap = "commitment.overlap";

    public const string CommitmentOverrideCoverage = "commitment.override_coverage";

    public const string CommitmentSemesterLockMissing = "commitment.semester_lock_missing";

    public const string CommitmentDeadlock = "commitment.deadlock";

    public const string CommitmentForbidden = "commitment.forbidden";

    /// <summary>The registry refused a malformed commitment: a check or foreign key of the table, or an invalid interval.</summary>
    public const string CommitmentInvalid = "commitment.invalid";

    /// <summary>The semester lock was not granted within the lock timeout; the whole operation may be retried.</summary>
    public const string CommitmentSemesterBusy = "commitment.semester_busy";

    /// <summary>A request body or parameter failed validation; used with 422 and the problem's <c>errors</c> member.</summary>
    public const string ValidationFailed = "validation.failed";

    /// <summary>A write arrived without <c>If-Match</c>; used with 428.</summary>
    public const string PreconditionRequired = "concurrency.precondition_required";

    /// <summary>The <c>If-Match</c> tag no longer matches the resource; used with 412.</summary>
    public const string PreconditionFailed = "concurrency.precondition_failed";

    /// <summary>The semester is archived and no longer accepts changes; used with 409.</summary>
    public const string CalendarSemesterArchived = "calendar.semester_archived";

    /// <summary>The week lies outside the semester's teaching weeks; used with 422.</summary>
    public const string CalendarWeekOutsideSemester = "calendar.week_outside_semester";

    /// <summary>The change would affect a semester that has published timetables; used with 409.</summary>
    public const string CalendarSemesterHasPublishedTimetables = "calendar.semester.has_published_timetables";

    /// <summary>The semester would exceed the supported number of weeks; used with 422.</summary>
    public const string CalendarSemesterTooManyWeeks = "calendar.semester.too_many_weeks";

    /// <summary>The delivery period is still referenced and cannot be removed or reshaped; used with 409.</summary>
    public const string CalendarDeliveryPeriodInUse = "calendar.delivery_period.in_use";

    /// <summary>A calendar row cannot be removed or changed because rows of other modules still reference it; used with 409.</summary>
    public const string CalendarStillReferenced = "calendar.still_referenced";

    /// <summary>The academic-year label is already taken; used with 409.</summary>
    public const string CalendarAcademicYearLabelTaken = "calendar.academic_year.label_taken";

    /// <summary>The requested semester status transition is not allowed; used with 409.</summary>
    public const string CalendarSemesterInvalidTransition = "calendar.semester.invalid_transition";

    /// <summary>The time-grid name is already taken; used with 409.</summary>
    public const string CalendarTimeGridNameTaken = "calendar.time_grid.name_taken";

    /// <summary>A calendar exception already exists for the date; used with 409.</summary>
    public const string CalendarExceptionAlreadyExists = "calendar.exception.already_exists";

    /// <summary>The semester already exists for the academic year and number; used with 409.</summary>
    public const string CalendarSemesterAlreadyExists = "calendar.semester.already_exists";

    /// <summary>The semester's dates overlap another semester of the same academic year; used with 409.</summary>
    public const string CalendarSemesterOverlaps = "calendar.semester.overlaps";

    /// <summary>The semester lock was not granted in time; used with 409, the whole operation may be retried.</summary>
    public const string CalendarSemesterBusy = "calendar.semester_busy";

    /// <summary>A room's features name a key that is not in the room-feature catalog; used with 422 (body) and 400 (search query).</summary>
    public const string SpacesRoomUnknownFeature = "spaces.room.unknown_feature";

    /// <summary>A room feature's type or an enum option is still used by rooms; used with 409.</summary>
    public const string SpacesRoomFeatureInUse = "spaces.room_feature.in_use";

    /// <summary>
    /// The room has published, current or future occurrences, or future event bookings, so it cannot be deactivated, shrunk,
    /// retyped or kept for events only; used with 409.
    /// </summary>
    public const string SpacesRoomHasPublishedOccurrences = "spaces.room.has_published_occurrences";

    /// <summary>The parts given for a divisible room break a composition rule; used with 422.</summary>
    public const string SpacesRoomCompositionInvalid = "spaces.room.composition_invalid";

    /// <summary>The building already has a room with this number; used with 409.</summary>
    public const string SpacesRoomDuplicate = "spaces.room.duplicate";

    /// <summary>A building with this code already exists; used with 409.</summary>
    public const string SpacesBuildingDuplicate = "spaces.building.duplicate";

    /// <summary>The building still has active rooms, so it cannot be deactivated before they are; used with 409.</summary>
    public const string SpacesBuildingHasActiveRooms = "spaces.building.has_active_rooms";

    /// <summary>The room data is locked by another request (lock timeout or deadlock); used with 409, the request may be retried.</summary>
    public const string SpacesRoomBusy = "spaces.room.busy";

    /// <summary>A faculty with this short code already exists; used with 409.</summary>
    public const string AcademicFacultyDuplicate = "academic.faculty.duplicate";

    /// <summary>A department with this code already exists; used with 409.</summary>
    public const string AcademicDepartmentDuplicate = "academic.department.duplicate";

    /// <summary>The faculty already has a program with this code; used with 409.</summary>
    public const string AcademicProgramDuplicate = "academic.program.duplicate";

    /// <summary>The program and academic year already have a group with this code; used with 409.</summary>
    public const string AcademicGroupDuplicate = "academic.group.duplicate";

    /// <summary>The program already has a course with this code; used with 409.</summary>
    public const string AcademicCourseDuplicate = "academic.course.duplicate";

    /// <summary>A group is placed under a parent that is not exactly one level above it, or a year node has a parent; used with 422.</summary>
    public const string AcademicGroupInvalidLevel = "academic.group.invalid_level";

    /// <summary>A group with no children has no size; used with 422.</summary>
    public const string AcademicGroupSizeRequired = "academic.group.size_required";

    /// <summary>
    /// The group cannot be deleted, or cannot get children, because bookings, sections, offering audiences or students refer to it;
    /// used with 409.
    /// </summary>
    public const string AcademicGroupHasCommitments = "academic.group.has_commitments";

    /// <summary>The group has children and cannot be deleted; used with 409.</summary>
    public const string AcademicGroupHasChildren = "academic.group.has_children";

    /// <summary>The course is already offered in the semester; used with 409.</summary>
    public const string AcademicOfferingDuplicate = "academic.offering.duplicate";

    /// <summary>
    /// A meeting series cannot be removed or moved because a placement or a scheduled session refers to it; used with 409.
    /// </summary>
    public const string AcademicSeriesRegenerationConflict = "academic.series.regeneration_conflict";

    /// <summary>
    /// A warning, not an error: the weeks of a component's custom mask are not as many as its sessions. It is reported in the
    /// <c>warnings</c> of a component update that is otherwise accepted.
    /// </summary>
    public const string AcademicComponentMaskSessionMismatch = "academic.component.mask_session_mismatch";

    /// <summary>
    /// A section names a teacher who is not affiliated with the section's scheduling faculty; used with 422 when a secretariat
    /// assigns the teacher to a section (the error carries the suggestion to add the affiliation first), and with 403 when a
    /// secretariat edits the availability of a teacher who is not affiliated with its faculty.
    /// </summary>
    public const string AvailabilityTeacherNotAffiliated = "availability.teacher.not_affiliated";

    /// <summary>The teacher data is locked by another request (lock timeout or deadlock); used with 409, the request may be retried.</summary>
    public const string AvailabilityTeacherBusy = "availability.teacher.busy";

    /// <summary>A section that a placement or a scheduled session refers to cannot be removed; used with 409.</summary>
    public const string AcademicSectionHasPlacements = "academic.section.has_placements";

    /// <summary>The scheduling faculty of a section is neither the initiating faculty nor a faculty present in the offering's audience; used with 422.</summary>
    public const string AcademicSectionSchedulingFacultyInvalid = "academic.section.scheduling_faculty_invalid";

    /// <summary>
    /// A warning, not an error: the expected size of a section is larger than the largest room of the types its component allows.
    /// It is reported in the <c>warnings</c> of the section.
    /// </summary>
    public const string AcademicSectionCapacityExceeded = "academic.section.capacity_exceeded";

    /// <summary>A decision or a comment on a coupling that is no longer <c>proposed</c>; used with 409.</summary>
    public const string AcademicCouplingNotProposed = "academic.coupling.not_proposed";

    /// <summary>The refusal of a coupling has no reason; used with 422.</summary>
    public const string AcademicCouplingReasonRequired = "academic.coupling.reason_required";

    /// <summary>
    /// The status of an offering cannot move to the one asked: an offering is marked ready from draft and cancelled from draft or
    /// ready, and a cancelled offering stays cancelled (P07); used with 409.
    /// </summary>
    public const string AcademicOfferingInvalidTransition = "academic.offering.invalid_transition";

    /// <summary>The offering is being changed by another request, which holds its rows; used with 409, and the request can be retried.</summary>
    public const string AcademicOfferingBusy = "academic.offering.busy";

    /// <summary>
    /// A section names a student group that is not in the accepted audience of the offering, neither as an audience group nor
    /// below one (INV-06); used with 422.
    /// </summary>
    public const string AcademicSectionGroupNotInAudience = "academic.section.group_not_in_audience";

    /// <summary>A group leaves the audience while a section of the offering still holds it or a group below it (INV-06); used with 409.</summary>
    public const string AcademicAudienceGroupInSection = "academic.audience.group_in_section";

    /// <summary>
    /// A warning, not an error: a group that got its first children keeps the size it had as an override, because the size does
    /// not equal the sum of its children. It is reported in the <c>warnings</c> of the child that was created.
    /// </summary>
    public const string AcademicGroupSizeOverrideKept = "academic.group.size_override_kept";

    /// <summary>The target of a rule does not exist, or is not in the rule's semester; used with 422.</summary>
    public const string RulesTargetNotFound = "rules.target.not_found";

    /// <summary>The parameters of a rule do not fit the schema of its type or have no sensible meaning; used with 422, the field errors keyed <c>params.&lt;name&gt;</c>.</summary>
    public const string RulesParamsInvalid = "rules.params.invalid";

    /// <summary>The <c>params</c> of a rule have a member the type does not define; used with 422.</summary>
    public const string RulesParamsUnknownMember = "rules.params.unknown_member";

    /// <summary>The strength of a rule is not the one its type fixes (<c>blocked_window</c> and <c>online_weeks</c> are hard, <c>avoid_window</c> is soft); used with 422.</summary>
    public const string RulesStrengthFixed = "rules.strength.fixed";

    /// <summary>The weight of a rule is missing on a soft rule, present on a hard one or outside 1 to 1000; used with 422.</summary>
    public const string RulesWeightInvalid = "rules.weight.invalid";

    /// <summary>An <c>alternate_with</c> rule that does not join two sections of the same biweekly component; used with 422.</summary>
    public const string RulesAlternateWithInvalid = "rules.alternate_with.invalid";

    /// <summary>The type of a rule is not in the catalog, or does not accept the target kind; used with 422.</summary>
    public const string RulesTypeInvalid = "rules.type.invalid";

    /// <summary>
    /// A warning, not an error: the rule contradicts a hard rule of the same target (BR-25). It is reported in the <c>warnings</c>
    /// of the write that is otherwise accepted.
    /// </summary>
    public const string RulesContradiction = "rules.contradiction";

    /// <summary>
    /// A warning, not an error: a rule on a teacher holds for the whole university, so the faculties the teacher is also affiliated
    /// with see it and the engine applies it there too (SRS-RUL-04).
    /// </summary>
    public const string RulesTeacherShared = "rules.teacher.shared";

    /// <summary>Another request holds the lock the rule write needs (lock timeout or deadlock); used with 409, the request may be retried.</summary>
    public const string RulesRuleBusy = "rules.rule.busy";

    /// <summary>The default code for a status that has no dedicated domain code.</summary>
    public static string ForStatus(int status) => status switch
    {
        StatusCodes.Status400BadRequest => MalformedRequest,
        StatusCodes.Status401Unauthorized => Unauthenticated,
        StatusCodes.Status403Forbidden => Forbidden,
        StatusCodes.Status404NotFound => NotFound,
        StatusCodes.Status429TooManyRequests => RateLimitExceeded,
        >= 500 => Unexpected,
        _ => "request.rejected",
    };

    /// <summary>The uploaded file is not a readable workbook or text table, or breaks a safety limit; used with 422.</summary>
    public const string ExchangeImportInvalidFormat = "exchange.import.invalid_format";

    /// <summary>A workbook cell holds a formula, which imports never accept; used as a row issue.</summary>
    public const string ExchangeImportFormulaNotAllowed = "exchange.import.formula_not_allowed";

    /// <summary>The file holds more data rows than one import accepts; used with 422.</summary>
    public const string ExchangeImportTooManyRows = "exchange.import.too_many_rows";

    /// <summary>The header of the file lacks a column the template requires; used with 422.</summary>
    public const string ExchangeImportMissingColumn = "exchange.import.missing_column";

    /// <summary>The header of the file names a column the template does not define; used as a warning.</summary>
    public const string ExchangeImportUnknownColumn = "exchange.import.unknown_column";

    /// <summary>The data changed between the preview and the commit of an import, so nothing was written; used with 409.</summary>
    public const string ExchangeImportStale = "exchange.import.stale";

    /// <summary>The preview has warnings and the commit did not accept them; used with 422.</summary>
    public const string ExchangeImportWarningsNotAccepted = "exchange.import.warnings_not_accepted";

    /// <summary>The import has no valid row (or the file has no data rows); used with 422.</summary>
    public const string ExchangeImportInvalid = "exchange.import.invalid";

    /// <summary>No import is available for this kind of file yet; used with 422.</summary>
    public const string ExchangeImportKindUnavailable = "exchange.import.kind_unavailable";

    /// <summary>The import job passed its expiry; its file is discarded when this is answered; used with 410.</summary>
    public const string ExchangeJobExpired = "exchange.job.expired";

    /// <summary>The import job is not in a state the operation accepts (for example it was already committed); used with 409.</summary>
    public const string ExchangeJobInvalidState = "exchange.job.invalid_state";

    /// <summary>The import ended in an unexpected failure; the job is <c>failed</c>.</summary>
    public const string ExchangeImportFailed = "exchange.import.failed";

    /// <summary>A row depends on a row that has an error, so it cannot be applied either; used as a row issue.</summary>
    public const string ExchangeImportDependsOnRow = "exchange.import.depends_on_row";

    /// <summary>A cell that must hold a whole number does not; used as a row issue.</summary>
    public const string ExchangeImportNotAnInteger = "exchange.import.not_an_integer";

    /// <summary>The row repeats the natural key of an earlier row of the file; used as a row issue.</summary>
    public const string ExchangeImportDuplicateInFile = "exchange.import.duplicate_in_file";

    /// <summary>The row names an entity that does not exist; used as a row issue.</summary>
    public const string ExchangeImportReferenceNotFound = "exchange.import.reference_not_found";

    /// <summary>The row's address already has an account or a pending invitation with other roles than the row names; used as a row issue.</summary>
    public const string ExchangeImportAccountConflict = "exchange.import.account_conflict";

    /// <summary>The row needs a building that does not exist and that the commit creates when confirmed; used as a row warning.</summary>
    public const string ExchangeImportBuildingCreated = "exchange.import.building_created";

    /// <summary>The privacy-notice version sent to be confirmed is not the current one; used with 422.</summary>
    public const string IdentityPrivacyNoticeVersionMismatch = "identity.privacy_notice.version_mismatch";

    /// <summary>The room is already taken for the requested interval, by a booking or another commitment; used with 409.</summary>
    public const string BookingsBookingSlotTaken = "bookings.booking.slot_taken";

    /// <summary>The booking is not held, so it cannot be confirmed; used with 409.</summary>
    public const string BookingsBookingNotHeld = "bookings.booking.not_held";

    /// <summary>The hold on the booking ran out before it was confirmed; used with 409.</summary>
    public const string BookingsBookingHoldExpired = "bookings.booking.hold_expired";

    /// <summary>The booking lies outside the semester it is made in; used with 422.</summary>
    public const string BookingsBookingOutsideSemester = "bookings.booking.outside_semester";

    /// <summary>No semester is current, so the <c>current</c> alias names nothing; used with 404.</summary>
    public const string SemesterNotCurrent = "calendar.semester.none_current";
}
