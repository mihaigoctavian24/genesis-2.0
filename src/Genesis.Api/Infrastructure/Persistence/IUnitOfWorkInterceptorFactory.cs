using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>Produces one EF interceptor per unit of work, so the interceptor knows the scope's context, connection and transaction.</summary>
internal interface IUnitOfWorkInterceptorFactory
{
    IInterceptor Create(IUnitOfWorkScope scope);
}
