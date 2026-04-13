using System;
using System.Collections.Generic;
using System.Linq;

namespace WISC.Data.Audit
{
    /// <summary>
    /// Audit Payload Builder - Generate JSON payloads independently
    /// No database required - pure in-memory building
    /// </summary>
    public class AuditPayloadBuilder : IAuditPayloadBuilder
    {
        public IQueryAuditBuilder StartQuery()
        {
            return new QueryAuditBuilder();
        }

        public IActionAuditBuilder StartAction()
        {
            return new ActionAuditBuilder();
        }

        public AuditPayload BuildRaw(AuditPayloadValues values)
        {
            return new AuditPayload
            {
                TransactionId = values.TransactionId,
                UserRequest = values.UserRequest,
                UserId = values.UserId,
                GeneratedSql = values.GeneratedSql,
                Success = values.Success,
                ProcessingTimeMs = values.ProcessingTimeMs,
                OperationType = values.OperationType,
                TableName = values.TableName,
                AffectedRows = values.AffectedRows,
                CreatedAt = KhaledDefaults.GetTimestamp()
            };
        }

        public IBatchAuditBuilder StartBatch()
        {
            return new BatchAuditBuilder();
        }
    }

    /// <summary>
    /// Query Audit Builder Implementation
    /// </summary>
    internal class QueryAuditBuilder : IQueryAuditBuilder
    {
        private readonly AuditPayload _payload;

        public QueryAuditBuilder()
        {
            _payload = new AuditPayload
            {
                TransactionId = Guid.NewGuid(),
                CreatedAt = KhaledDefaults.GetTimestamp()
            };
        }

        public IQueryAuditBuilder WithUser(Guid userId, string? userName = null)
        {
            _payload.UserId = userId;
            _payload.UserName = userName;
            return this;
        }

        public IQueryAuditBuilder WithRequest(string userRequest)
        {
            _payload.UserRequest = userRequest;
            return this;
        }

        public IQueryAuditBuilder WithGeneratedSql(string sql)
        {
            _payload.GeneratedSql = sql;
            return this;
        }

        public IQueryAuditBuilder WithIntent(string detectedIntent)
        {
            _payload.DetectedIntent = detectedIntent;
            return this;
        }

        public IQueryAuditBuilder WithResult(bool success, string? errorMessage = null)
        {
            _payload.Success = success;
            _payload.ErrorMessage = errorMessage;
            return this;
        }

        public IQueryAuditBuilder WithTiming(long processingTimeMs)
        {
            _payload.ProcessingTimeMs = processingTimeMs;
            return this;
        }

        public IQueryAuditBuilder WithClientInfo(string? ip = null, string? userAgent = null)
        {
            _payload.ClientIp = ip;
            // UserAgent can be stored in ExtensionJson if needed
            return this;
        }

        public IQueryAuditBuilder WithDatabase(Guid? databaseId = null)
        {
            _payload.DatabaseId = databaseId;
            return this;
        }

        public AuditPayload Build()
        {
            // Ensure CreatedAt is always set to UtcNow at build time
            _payload.CreatedAt = KhaledDefaults.GetTimestamp();
            return _payload;
        }
    }

    /// <summary>
    /// Action Audit Builder Implementation
    /// </summary>
    internal class ActionAuditBuilder : IActionAuditBuilder
    {
        private readonly AuditPayload _payload;

        public ActionAuditBuilder()
        {
            _payload = new AuditPayload
            {
                TransactionId = Guid.NewGuid(),
                RowPayload = new RowChangePayload(),
                CreatedAt = KhaledDefaults.GetTimestamp()
            };
        }

        public IActionAuditBuilder WithUser(Guid userId, string? userName = null)
        {
            _payload.UserId = userId;
            _payload.UserName = userName;
            return this;
        }

        public IActionAuditBuilder WithOperation(string operationType, string tableName)
        {
            _payload.OperationType = operationType;
            _payload.TableName = tableName;
            _payload.RowPayload!.TableName = tableName;
            _payload.RowPayload.Operation = operationType;
            return this;
        }

        public IActionAuditBuilder WithSql(string generatedSql)
        {
            _payload.GeneratedSql = generatedSql;
            return this;
        }

        public IActionAuditBuilder WithAffectedRows(int count)
        {
            _payload.AffectedRows = count;
            return this;
        }

        public IActionAuditBuilder WithBeforeAndAfter(object? beforeState, object? afterState)
        {
            if (beforeState != null)
            {
                _payload.RowPayload!.BeforeValues = ConvertToDictionary(beforeState);
            }
            if (afterState != null)
            {
                _payload.RowPayload!.AfterValues = ConvertToDictionary(afterState);
            }
            return this;
        }

        public IActionAuditBuilder WithTransaction(Guid transactionId)
        {
            _payload.TransactionId = transactionId;
            return this;
        }

        public IActionAuditBuilder WithResult(bool success, string? errorMessage = null)
        {
            _payload.Success = success;
            _payload.ErrorMessage = errorMessage;
            return this;
        }

        public IActionAuditBuilder WithTiming(long processingTimeMs)
        {
            _payload.ProcessingTimeMs = processingTimeMs;
            return this;
        }

        public IActionAuditBuilder WithRlsInfo(Guid? tenantId, bool rlsApplied)
        {
            _payload.RlsContext = new RlsAuditContext
            {
                TenantId = tenantId,
                RlsApplied = rlsApplied
            };
            return this;
        }

        public AuditPayload Build()
        {
            // Ensure CreatedAt is always set to UtcNow at build time
            _payload.CreatedAt = KhaledDefaults.GetTimestamp();
            return _payload;
        }

        private Dictionary<string, object> ConvertToDictionary(object obj)
        {
            var dict = new Dictionary<string, object>();
            var properties = obj.GetType().GetProperties();
            foreach (var prop in properties)
            {
                var value = prop.GetValue(obj);
                if (value != null)
                {
                    dict[prop.Name] = value;
                }
            }
            return dict;
        }
    }

    /// <summary>
    /// Batch Audit Builder Implementation
    /// </summary>
    internal class BatchAuditBuilder : IBatchAuditBuilder
    {
        private readonly List<AuditPayload> _items = new();
        private readonly Guid _batchId = Guid.NewGuid();

        public IBatchAuditBuilder Add(AuditPayload payload)
        {
            _items.Add(payload);
            return this;
        }

        public IBatchAuditBuilder AddRange(IEnumerable<AuditPayload> payloads)
        {
            _items.AddRange(payloads);
            return this;
        }

        public BatchAuditPayload Build()
        {
            return new BatchAuditPayload
            {
                BatchId = _batchId,
                Items = _items.ToList()
            };
        }
    }
}
