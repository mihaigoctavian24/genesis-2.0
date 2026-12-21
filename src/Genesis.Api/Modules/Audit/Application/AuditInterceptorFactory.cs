using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Public;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Genesis.Api.Modules.Audit.Application;

internal sealed class AuditInterceptorFactory(IAuditWriter writer) : IUnitOfWorkInterceptorFactory
{
    public IInterceptor Create(IUnitOfWorkScope scope) => new AuditSaveChangesInterceptor(scope, writer);
}
