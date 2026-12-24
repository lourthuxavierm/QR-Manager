using System.Linq.Expressions;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using QrManager.Domain.Common;

namespace QrManager.Infrastructure.Data.Configurations;

/// <summary>
/// snake_case columns (<c>Id</c> is <c>record_id</c>, <c>OrganizationId</c> is <c>org_id</c>), enums as UPPER_SNAKE text,
/// JSON columns as jsonb, and the fail-closed tenant filter.
/// </summary>
public static class ModelConventions
{
    private static readonly HashSet<string> JsonProperties = ["EncodedPayload", "DesignConfig", "OldValues", "NewValues", "InputData", "SubscribedEvents", "ConditionValue"];

    public static void Apply(ModelBuilder modelBuilder, QrManagerDbContext context)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes().ToList())
        {
            foreach (var property in entity.GetProperties().ToList())
            {
                property.SetColumnName(ColumnName(property.Name));
                var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (type.IsEnum) property.SetValueConverter(EnumConverter(type));
                if (JsonProperties.Contains(property.Name)) property.SetColumnType("jsonb");
            }

            if (typeof(ITenantOwned).IsAssignableFrom(entity.ClrType) || typeof(ITenantOptional).IsAssignableFrom(entity.ClrType))
                modelBuilder.Entity(entity.ClrType).HasQueryFilter(TenantFilter(entity.ClrType, context));
        }
    }

    public static string ColumnName(string property) => property switch
    {
        "Id" => "record_id",
        "OrganizationId" => "org_id",
        _ => Snake(property),
    };

    /// <summary>PastDue to past_due.</summary>
    public static string Snake(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0) builder.Append('_');
            builder.Append(char.ToLowerInvariant(name[i]));
        }
        // AddressLine1 is address_line1, as in the schema.
        return builder.ToString();
    }

    private static ValueConverter EnumConverter(Type type) =>
        (ValueConverter)Activator.CreateInstance(typeof(UpperSnakeEnumConverter<>).MakeGenericType(type))!;

    /// <summary>
    /// <c>e =&gt; context.IsPlatformScope || e.OrganizationId == context.CurrentOrganizationId</c>, plus platform rows for
    /// <see cref="ITenantOptional"/>. EF replaces the captured context with the one running the query.
    /// </summary>
    private static LambdaExpression TenantFilter(Type clrType, QrManagerDbContext context)
    {
        var entity = Expression.Parameter(clrType, "e");
        var self = Expression.Constant(context);
        var organization = Expression.Convert(Expression.Property(entity, nameof(ITenantOwned.OrganizationId)), typeof(long?));
        Expression body = Expression.AndAlso(
            Expression.NotEqual(Expression.Property(self, nameof(QrManagerDbContext.CurrentOrganizationId)), Expression.Constant(null, typeof(long?))),
            Expression.Equal(organization, Expression.Property(self, nameof(QrManagerDbContext.CurrentOrganizationId))));
        if (typeof(ITenantOptional).IsAssignableFrom(clrType))
            body = Expression.OrElse(Expression.Equal(organization, Expression.Constant(null, typeof(long?))), body);
        return Expression.Lambda(Expression.OrElse(Expression.Property(self, nameof(QrManagerDbContext.IsPlatformScope)), body), entity);
    }
}

/// <summary>Stores an enum as UPPER_SNAKE text, e.g. <c>PAST_DUE</c>.</summary>
public sealed class UpperSnakeEnumConverter<TEnum>() : ValueConverter<TEnum, string>(value => Write(value), text => Read(text)) where TEnum : struct, Enum
{
    public static string Write(TEnum value) => ModelConventions.Snake(value.ToString()).ToUpperInvariant();
    public static TEnum Read(string text) => Enum.Parse<TEnum>(text.Replace("_", ""), ignoreCase: true);
}
