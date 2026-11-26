using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration.Extensions;

/// <summary>
///     Model builder extensions
/// </summary>
/// <remarks>
///     This class contains extension methods for the model builder.
///     It includes a method to use the snake case and/or plural naming convention according to an object type.
///     It also pluralizes the table names.
/// </remarks>
public static class ModelBuilderExtensions
{
   /// <summary>
   ///     Use snake case naming convention
   /// </summary>
   /// <remarks>
   ///     This method sets the naming convention for the database tables, columns, keys, foreign keys and indexes to snake
   ///     case.
   /// </remarks>
   /// <param name="namespacePrefixes">When given, only entity types whose aggregate root lives under one of these namespaces.</param>
   public static void UseSnakeCaseNamingConvention(this ModelBuilder builder, params string[] namespacePrefixes)
   {
      foreach (var entity in builder.Model.GetEntityTypes())
      {
         if (namespacePrefixes.Length > 0 && !namespacePrefixes.Any(prefix => RootNamespace(entity).StartsWith(prefix, StringComparison.Ordinal)))
            continue;

         var tableName = entity.GetTableName();
         if (!string.IsNullOrEmpty(tableName)) entity.SetTableName(tableName.ToPlural().ToSnakeCase());

         foreach (var property in entity.GetProperties())
            property.SetColumnName(property.GetColumnName().ToSnakeCase());

         foreach (var key in entity.GetKeys())
         {
            var keyName = key.GetName();
            if (!string.IsNullOrEmpty(keyName)) key.SetName(keyName.ToSnakeCase());
         }

         foreach (var foreignKey in entity.GetForeignKeys())
         {
            var foreignKeyName = foreignKey.GetConstraintName();
            if (!string.IsNullOrEmpty(foreignKeyName)) foreignKey.SetConstraintName(foreignKeyName.ToSnakeCase());
         }

         foreach (var index in entity.GetIndexes())
         {
            var indexDatabaseName = index.GetDatabaseName();
            if (!string.IsNullOrEmpty(indexDatabaseName)) index.SetDatabaseName(indexDatabaseName.ToSnakeCase());
         }
      }
   }

   /// <summary>
   ///     Puts every entity type whose aggregate root lives under <paramref name="namespacePrefix"/> (owned types included) into
   ///     <paramref name="schema"/>, unless a schema was configured explicitly.
   /// </summary>
   public static void UseSchemaFor(this ModelBuilder builder, string namespacePrefix, string schema)
   {
      foreach (var entity in builder.Model.GetEntityTypes())
      {
         if (!RootNamespace(entity).StartsWith(namespacePrefix, StringComparison.Ordinal)) continue;
         if (entity.GetSchema() is null) entity.SetSchema(schema);
      }
   }

   private static string RootNamespace(Microsoft.EntityFrameworkCore.Metadata.IMutableEntityType entity)
   {
      var root = entity;
      while (root.FindOwnership() is { } ownership) root = ownership.PrincipalEntityType;
      return root.ClrType.Namespace ?? string.Empty;
   }
}
