using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations;

public partial class KnowledgeIngestion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE EXTENSION IF NOT EXISTS vector;
            CREATE TABLE ingestion (
                version_id uuid REFERENCES "DocumentVersion" ("Id"),
                pipeline text NOT NULL,
                state text NOT NULL DEFAULT 'PENDING' CHECK (state IN ('PENDING','PROCESSING','READY','FAILED')),
                attempts integer NOT NULL DEFAULT 0 CHECK (attempts BETWEEN 0 AND 3),
                available_at timestamptz NOT NULL DEFAULT now(),
                lease uuid,
                PRIMARY KEY (version_id, pipeline),
                CHECK ((state = 'PROCESSING') = (lease IS NOT NULL))
            );
            CREATE INDEX ingestion_due ON ingestion (pipeline, available_at)
                WHERE state IN ('PENDING','PROCESSING');

            CREATE TABLE chunk_embedding (
                version_id uuid NOT NULL,
                ordinal integer NOT NULL,
                pipeline text NOT NULL,
                embedding vector NOT NULL CHECK (vector_norm(embedding) > 0),
                PRIMARY KEY (version_id, pipeline, ordinal),
                FOREIGN KEY (version_id, ordinal) REFERENCES "DocumentChunk" ("VersionId", "Ordinal"),
                FOREIGN KEY (version_id, pipeline) REFERENCES ingestion ON DELETE CASCADE,
                CHECK (vector_dims(embedding) = split_part(pipeline, ':', 3)::integer)
            );
            CREATE INDEX embedding_cosine ON chunk_embedding
                USING hnsw ((embedding::vector(256)) vector_cosine_ops)
                WHERE vector_dims(embedding) = 256;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE chunk_embedding; DROP TABLE ingestion;");
}
