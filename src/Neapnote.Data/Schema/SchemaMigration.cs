namespace Neapnote.Data.Schema;

/// <summary>One schema step. <see cref="Version"/> is the schema version after the step has run.</summary>
internal sealed record SchemaMigration(int Version, string Sql);
