using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Wisc.Mind.Application.Interfaces
{
    /// <summary>
    /// Vector Search Service - pgvector integration for Semantic Search
    /// </summary>
    public interface IVectorSearchService
    {
        Task<List<SemanticMatch>> SearchAsync(string query, string targetType = null, int topK = 10);
        Task IndexDocumentAsync(Guid targetId, string targetType, string text, List<string> keywords);
        Task<float[]> GenerateEmbeddingAsync(string text);
    }

    public class SemanticMatch
    {
        public Guid TargetId { get; set; }
        public string TargetType { get; set; } = "";
        public string MatchedText { get; set; } = "";
        public double Similarity { get; set; }
        public string Keywords { get; set; } = "";
    }
}
