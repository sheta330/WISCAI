using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Wisc.Mind.Application.Interfaces;

namespace Wisc.Mind.Application.Services
{
    /// <summary>
    /// PgVector Search Service - 50ms target response time
    /// </summary>
    public class PgVectorSearchService : IVectorSearchService
    {
        private readonly string _connectionString;
        private readonly ILogger<PgVectorSearchService> _logger;

        public PgVectorSearchService(IOptions<PgVectorOptions> options, ILogger<PgVectorSearchService> logger)
        {
            _connectionString = options.Value.ConnectionString;
            _logger = logger;
        }

        public async Task<List<SemanticMatch>> SearchAsync(string query, string targetType = null, int topK = 10)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            
            try
            {
                // Generate embedding for query (simplified - in production use OpenAI/HuggingFace)
                var queryEmbedding = await GenerateEmbeddingAsync(query);
                var embeddingString = $"[{string.Join(",", queryEmbedding)}]";

                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();

                // Ensure pgvector extension exists
                await using (var cmd = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector", conn))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Hybrid search: Vector similarity + Keyword matching
                var sql = $@"
                    SELECT 
                        ssi.TargetId,
                        ssi.TargetType,
                        ssi.Keywords,
                        ssi.Synonyms,
                        -- Cosine similarity for vector search
                        1 - (ssi.Embedding <=> @embedding::vector) as vector_similarity,
                        -- Keyword matching score
                        CASE 
                            WHEN ssi.Keywords ILIKE '%' || @query || '%' THEN 1.0
                            WHEN ssi.Synonyms ILIKE '%' || @query || '%' THEN 0.8
                            ELSE 0.0
                        END as keyword_score
                    FROM SemanticSearchIndex ssi
                    WHERE ssi.Embedding IS NOT NULL
                    {(targetType != null ? "AND ssi.TargetType = @targetType" : "")}
                    ORDER BY (vector_similarity * 0.7 + keyword_score * 0.3) DESC
                    LIMIT @topK;
                ";

                var results = new List<SemanticMatch>();
                await using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("embedding", embeddingString);
                    cmd.Parameters.AddWithValue("query", query);
                    cmd.Parameters.AddWithValue("topK", topK);
                    if (targetType != null)
                        cmd.Parameters.AddWithValue("targetType", targetType);

                    await using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        results.Add(new SemanticMatch
                        {
                            TargetId = reader.GetGuid(0),
                            TargetType = reader.GetString(1),
                            Keywords = reader.GetString(2),
                            MatchedText = reader.IsDBNull(3) ? "" : reader.GetString(3),
                            Similarity = reader.GetDouble(4)
                        });
                    }
                }

                stopwatch.Stop();
                _logger.LogInformation("Vector search completed in {ElapsedMs}ms for query: {Query}", 
                    stopwatch.ElapsedMilliseconds, query);

                return results;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Vector search failed for query: {Query}", query);
                return new List<SemanticMatch>();
            }
        }

        public async Task IndexDocumentAsync(Guid targetId, string targetType, string text, List<string> keywords)
        {
            try
            {
                var embedding = await GenerateEmbeddingAsync(text);
                var embeddingString = $"[{string.Join(",", embedding)}]";

                using var conn = new NpgsqlConnection(_connectionString);
                await conn.OpenAsync();

                var sql = @"
                    INSERT INTO SemanticSearchIndex (Id, TargetType, TargetId, Keywords, Embedding, CreatedAt)
                    VALUES (@id, @targetType, @targetId, @keywords, @embedding::vector, NOW())
                    ON CONFLICT (TargetType, TargetId) DO UPDATE SET
                        Keywords = EXCLUDED.Keywords,
                        Embedding = EXCLUDED.Embedding,
                        UpdatedAt = NOW();
                ";

                await using var cmd = new NpgsqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("id", Guid.NewGuid());
                cmd.Parameters.AddWithValue("targetType", targetType);
                cmd.Parameters.AddWithValue("targetId", targetId);
                cmd.Parameters.AddWithValue("keywords", string.Join(" ", keywords));
                cmd.Parameters.AddWithValue("embedding", embeddingString);

                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to index document: {TargetId}", targetId);
            }
        }

        public Task<float[]> GenerateEmbeddingAsync(string text)
        {
            // Simplified embedding generation
            // In production: Use OpenAI, HuggingFace, or local model
            // For now: Hash-based vector as placeholder
            var embedding = new float[384]; // Standard embedding size
            var random = new Random(text.GetHashCode());
            
            for (int i = 0; i < embedding.Length; i++)
            {
                embedding[i] = (float)(random.NextDouble() * 2 - 1); // -1 to 1
            }

            // Normalize
            var magnitude = Math.Sqrt(embedding.Sum(x => x * x));
            for (int i = 0; i < embedding.Length; i++)
            {
                embedding[i] = (float)(embedding[i] / magnitude);
            }

            return Task.FromResult(embedding);
        }

        /// <summary>
        /// Initialize pgvector extension and indexes
        /// </summary>
        public async Task InitializeAsync()
        {
            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();

            // Create extension
            await using (var cmd = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS vector", conn))
            {
                await cmd.ExecuteNonQueryAsync();
            }

            // Add vector column if not exists
            await using (var cmd = new NpgsqlCommand(@"
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM information_schema.columns 
                                   WHERE table_name = 'semanticsearchindex' 
                                   AND column_name = 'embedding') THEN
                        ALTER TABLE SemanticSearchIndex ADD COLUMN Embedding vector(384);
                    END IF;
                END $$;
            ", conn))
            {
                await cmd.ExecuteNonQueryAsync();
            }

            // Create vector index for fast similarity search
            await using (var cmd = new NpgsqlCommand(@"
                CREATE INDEX IF NOT EXISTS idx_semantic_embedding 
                ON SemanticSearchIndex USING ivfflat (Embedding vector_cosine_ops)
                WITH (lists = 100);
            ", conn))
            {
                try
                {
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not create vector index - may need more data");
                }
            }

            _logger.LogInformation("PgVector initialized successfully");
        }
    }
}
