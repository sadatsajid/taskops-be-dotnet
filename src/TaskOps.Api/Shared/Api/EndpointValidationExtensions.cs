using FluentValidation;
using TaskOps.Application.SharedKernel.Api;

namespace TaskOps.Api.Shared.Api;

public static class EndpointValidationExtensions
{
    public static async Task<IResult?> ValidateRequestAsync<TRequest>(
        this HttpContext httpContext,
        TRequest request,
        CancellationToken cancellationToken)
    {
        var validator = httpContext.RequestServices.GetService<IValidator<TRequest>>();
        if (validator is null)
        {
            return null;
        }

        var validation = await validator.ValidateAsync(request, cancellationToken);
        return validation.IsValid ? null : EndpointResults.ValidationProblem(validation.ToErrorDictionary());
    }

    public static RouteHandlerBuilder WithRequestValidation<TRequest>(this RouteHandlerBuilder builder)
    {
        return builder.AddEndpointFilter(async (context, next) =>
        {
            var validator = context.HttpContext.RequestServices.GetService<IValidator<TRequest>>();
            if (validator is null)
            {
                return await next(context);
            }

            var request = context.Arguments.OfType<TRequest>().FirstOrDefault();
            if (request is null)
            {
                return await next(context);
            }

            var validation = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
            return validation.IsValid
                ? await next(context)
                : EndpointResults.ValidationProblem(validation.ToErrorDictionary());
        });
    }
}
