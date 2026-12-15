using Eleven.Api.Controllers;
using Eleven.Application.Admissions.DTOs;
using Eleven.Application.Pricing.Discounts.DTOs;
using Eleven.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Reflection;
using System.Text.Json.Nodes;

namespace Eleven.Api.Configuration;

public sealed class AdmissionsSwagger : ISchemaFilter, IOperationFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema model) return;
        if (context.Type == typeof(CreateDiscountRequest))
        {
            model.Required = new HashSet<string> { "name", "type", "value" };
            model.Example = JsonNode.Parse("""
                {
                  "code":"ELEVEN20","name":"20% off the selected course","type":1,"value":20,"scope":2,
                  "courseIds":["11111111-1111-4111-8111-111111111111"],
                  "eligibleStudentIds":["22222222-2222-4222-8222-222222222222"],
                  "startsAt":"2027-01-01T00:00:00Z","endsAt":"2027-02-01T00:00:00Z",
                  "globalLimit":100,"perStudentLimit":1,"maxDiscountAmount":300,"isActive":true,"stacking":1
                }
                """);
        }
        if (context.Type == typeof(Selection) || context.Type == typeof(Submission))
        {
            var example = new JsonObject
            {
                ["cohortId"] = "33333333-3333-4333-8333-333333333333",
                ["planId"] = "44444444-4444-4444-8444-444444444444",
                ["couponCodes"] = new JsonArray("ELEVEN20")
            };
            if (context.Type == typeof(Submission))
            {
                example["clientRequestId"] = "checkout-01";
                example["quoteReference"] = "copy-from-preview";
                example["joinWaitlistIfFull"] = true;
            }
            model.Example = example;
        }
        if (context.Type.IsEnum && context.Type.Namespace?.StartsWith("Eleven.Domain") == true)
            model.Description = string.Join(", ", Enum.GetValues(context.Type).Cast<object>()
                .Select(x => $"{Convert.ToInt32(x)} = {x}"));
        if (context.Type.Namespace?.StartsWith("Eleven.Application.Admissions") == true ||
            context.Type.Namespace?.StartsWith("Eleven.Application.Pricing.Discounts") == true)
        {
            var args = context.Type.GetConstructors().OrderByDescending(c => c.GetParameters().Length)
                .FirstOrDefault()?.GetParameters() ?? [];
            var required = args.Where(p => !p.HasDefaultValue && Nullable.GetUnderlyingType(p.ParameterType) == null &&
                new NullabilityInfoContext().Create(p).ReadState != NullabilityState.Nullable)
                .Select(p => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(p.Name!)).ToHashSet();
            if (required.Count != 0) model.Required = required;
        }
    }

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType == typeof(AdmissionsCatalogController)) operation.Security = [];
        var permissions = context.MethodInfo.GetCustomAttributes<HasPermissionAttribute>().Select(x => x.Policy).ToArray();
        if (permissions.Length != 0) operation.Description = $"Requires {string.Join(" and ", permissions)}.";
        if (context.MethodInfo.DeclaringType == typeof(MeEnrollmentRequestsController))
            operation.Description = "Requires a Student token. The authenticated account owns the request.";
    }
}
