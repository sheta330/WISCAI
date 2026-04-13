# BRUTAL AUDIT REMEDIATION PLAN
**Generated:** 2026-04-13  
**Source:** BRUTAL_ARCHITECTURAL_SECURITY_AUDIT.md  
**Priority:** CRITICAL - Production Blockers

---

## 🚨 CRITICAL (Block Production) - Week 1

### [CRIT-1] Implement Row-Level Security (RLS)
**Location:** `Src/Models/AiPermissionMatrix.cs`  
**Impact:** User A can DELETE User B's data  
**Assignee:** TBD  
**ETA:** 3 days

- [ ] Add `RowSecurityPolicy` class with TenantId/UserId column mappings
- [ ] Modify `CheckPermission()` to return row-level filter expression
- [ ] Add `ApplyRowLevelSecurity()` method to auto-inject WHERE clauses
- [ ] Update `CommandExecutor` to apply RLS BEFORE execution
- [ ] Unit tests: Verify tenant isolation across all DML types
- [ ] Integration test: Multi-tenant data access validation

**Files to Modify:**
- `Src/Models/AiPermissionMatrix.cs`
- `Src/Services/CommandExecutor.cs`

---

### [CRIT-2] Fix Transaction-Audit Gap (Ghost Transactions)
**Location:** `Src/Services/CommandExecutor.cs:227-252`  
**Impact:** Compliance violation - committed data with no audit trail  
**Assignee:** TBD  
**ETA:** 2 days

- [ ] Implement Outbox Pattern: Create `TransactionOutbox` table
- [ ] Modify `CommandExecutor` to write to outbox IN SAME TRANSACTION
- [ ] Create background service `OutboxProcessor` to move to audit log
- [ ] Add retry logic with exponential backoff for audit failures
- [ ] Add alerting when outbox has >100 unprocessed items

**Files to Modify:**
- `Src/Services/CommandExecutor.cs`
- `Src/Data/WiscMindDbContext.cs` (add Outbox entity)
- `Src/Services/OutboxProcessor.cs` (new)

---

### [CRIT-3] Add Abandoned Transaction Cleanup
**Location:** `Src/DynamicAgents/Rag/TransactionOrchestrator.cs:28`  
**Impact:** Memory leak → OOM crash  
**Assignee:** TBD  
**ETA:** 1 day

- [ ] Add `LastActivityAt` timestamp to `TransactionContext`
- [ ] Create `TransactionCleanupBackgroundService`
- [ ] Implement 30-minute TTL for abandoned transactions
- [ ] Auto-rollback stale transactions and alert
- [ ] Add metrics: `_activeTransactions.Count` to monitoring

**Files to Modify:**
- `Src/DynamicAgents/Rag/TransactionOrchestrator.cs`
- `Src/DynamicAgents/Rag/Models/TransactionContext.cs`
- `Src/Services/TransactionCleanupBackgroundService.cs` (new)

---

## ⚠️ HIGH (Fix Before Scale) - Week 2

### [HIGH-1] Fix Empty Catch Blocks (Silent Failures)
**Locations:**
- `Src/Controllers/MultiIntentController.cs:320`
- `Src/DynamicAgents/Logging/DynamicAgentPerformanceLogger.cs:194`
**Impact:** Silent data corruption, undetected errors  
**ETA:** 1 day

- [ ] Replace `catch { }` with proper logging + re-throw
- [ ] Add `try-catch` policy: log + return error, never swallow
- [ ] Add static analysis rule to CI to prevent empty catches

**Code Pattern:**
```csharp
// BEFORE:
catch { }

// AFTER:
catch (Exception ex)
{
    _logger.LogError(ex, "Failed to convert value in MultiIntentController");
    throw; // or return specific error
}
```

---

### [HIGH-2] Add Circular Dependency Pre-Validation
**Location:** `Src/DynamicAgents/Rag/TransactionOrchestrator.cs:454`  
**Impact:** Wasted DB resources, late failure  
**ETA:** 1 day

- [ ] Move circular dependency detection to `MultiStepOperation.Validate()`
- [ ] Implement graph cycle detection (DFS) before transaction starts
- [ ] Return validation error BEFORE acquiring DB connection
- [ ] Add unit tests for circular dependency scenarios

---

### [HIGH-3] Sanitize Business Rules for Prompt Injection
**Location:** `Src/Services/BusinessRuleProvider.cs`  
**Impact:** Malicious rules can inject DROP/TRUNCATE commands  
**ETA:** 2 days

- [ ] Add `ForbiddenKeywords` validation to business rules
- [ ] Scan rules for: DROP, TRUNCATE, DELETE, UPDATE, INSERT patterns
- [ ] Add rule approval workflow (pending → approved → active)
- [ ] Log rule usage and alert on suspicious patterns
- [ ] Add rate limiting: max 10 rules per database

---

### [HIGH-4] Implement Tiered Metadata Strategy
**Location:** `Src/Services/HierarchicalMetadataFetcher.cs`  
**Impact:** LLM context window exceeded at ~300 tables  
**ETA:** 3 days

- [ ] Add table count threshold (50 tables)
- [ ] Below threshold: current hierarchical approach
- [ ] Above threshold: embeddings-based semantic retrieval
- [ ] Add `MetadataTier` enum: Minimal | Standard | Full
- [ ] Implement column relevance scoring (not all columns, only relevant ones)
- [ ] Add caching layer for metadata embeddings

---

### [HIGH-5] Change Default Isolation Level
**Location:** `Src/DynamicAgents/Rag/TransactionOrchestrator.cs:70`  
**Impact:** Deadlocks and contention under load  
**ETA:** 0.5 day

- [ ] Change `IsolationLevel.Serializable` → `IsolationLevel.ReadCommitted`
- [ ] Add `OverrideIsolationLevel` property for critical operations
- [ ] Add optimistic concurrency for UPDATE operations
- [ ] Document isolation level choice in code comments

---

## ⚠️ MEDIUM (Technical Debt) - Week 3-4

### [MED-1] Refactor RagOrchestrator (God Object)
**Location:** `Src/DynamicAgents/Rag/RagOrchestrator.cs`  
**Impact:** 9 dependencies, violates SRP  
**ETA:** 3 days

- [ ] Split into `QueryPlanningOrchestrator` (intent → metadata → prompt)
- [ ] Split into `ExecutionOrchestrator` (validation → dry-run → execution)
- [ ] Keep `RagOrchestrator` as facade coordinating both
- [ ] Move `GenerateSqlAsync()` to `SqlGenerationService`
- [ ] Update all references and unit tests

---

### [MED-2] Fix Table Extraction Regex
**Location:** `Src/Services/CommandExecutor.cs:421-447`  
**Impact:** Fails on schema-qualified names `[dbo].[Users]`  
**ETA:** 1 day

- [ ] Update regex to handle: schema.table, [bracketed], "quoted" names
- [ ] Add test cases for: `dbo.Users`, `[dbo].[User Accounts]`, `"public"."users"`
- [ ] Handle PostgreSQL schema notation: `public.users`
- [ ] Add fallback: if regex fails, deny operation (fail secure)

---

### [MED-3] Audit Log Failure Alerting
**Location:** `Src/Services/AuditService.cs:75-80`  
**Impact:** Missing audit logs undetected  
**ETA:** 1 day

- [ ] Change `return Guid.Empty` to emit alert event
- [ ] Add `AuditFailure` metric to monitoring dashboard
- [ ] Create alert: >5 audit failures in 5 minutes = P1 incident
- [ ] Queue failed audits for retry

---

### [MED-4] Add Cross-Step Data Passing
**Location:** `Src/DynamicAgents/Rag/Models/MultiStepOperation.cs:261-281`  
**Impact:** No way to pass Step 1 results to Step 2  
**ETA:** 2 days

- [ ] Add `InputMappings` dictionary to `OperationStepDefinition`
- [ ] Add `OutputData` capture in `ExecuteMultiStepAsync`
- [ ] Implement variable substitution: `${Step1.Output.InsertedId}`
- [ ] Add SQL parameter binding for cross-step data
- [ ] Unit tests: Multi-step INSERT → UPDATE with ID passing

---

## 📝 LOW (Polish) - Backlog

### [LOW-1] Configurable Timeouts
- [ ] Add per-operation timeout configuration
- [ ] Current: hardcoded 5 minutes

### [LOW-2] Connection String Hash Entropy
- [ ] Use full SHA256 hash instead of GUID conversion
- [ ] Add collision detection and handling

### [LOW-3] Add Rate Limiting to SmartQueryController
- [ ] Max 100 queries per minute per user
- [ ] Max 10 DML operations per minute per user

### [LOW-4] Add Query Complexity Scoring
- [ ] Score queries by: table count, join complexity, estimated rows
- [ ] Reject queries with complexity score > threshold

---

## 📈 Implementation Order

### Sprint 1 (Week 1) - PRODUCTION BLOCKERS
```
Day 1-2: [CRIT-2] Transaction-Audit Gap
Day 2-4: [CRIT-1] Row-Level Security
Day 4-5: [CRIT-3] Transaction Cleanup
```

### Sprint 2 (Week 2) - HIGH PRIORITY
```
Day 1: [HIGH-1] Empty Catch Blocks
Day 2: [HIGH-2] Circular Dependency Pre-Validation
Day 3-4: [HIGH-3] Business Rule Sanitization
Day 5: [HIGH-4] Tiered Metadata (part 1)
```

### Sprint 3 (Week 3-4) - TECHNICAL DEBT
```
Week 3: [MED-1] RagOrchestrator Refactor
Week 4: [MED-2], [MED-3], [MED-4]
```

---

## ✅ Definition of Done

### For Each Task:
- [ ] Code implemented and reviewed
- [ ] Unit tests passing (>80% coverage)
- [ ] Integration tests passing
- [ ] Documentation updated
- [ ] Security review (for CRIT/HIGH items)
- [ ] Deployed to staging
- [ ] Performance tested (if applicable)

### Production Ready Criteria:
- [ ] All CRITICAL items complete
- [ ] Security review signed off
- [ ] Load test: 100 concurrent transactions
- [ ] Penetration test: no RLS bypass, no injection vectors
- [ ] Compliance review: audit trail integrity validated

---

**Next Action:** Pick [CRIT-1] or [CRIT-2] and start implementation immediately.

**Status Tracker:**
- [ ] CRITICAL: 0/3 complete
- [ ] HIGH: 0/5 complete
- [ ] MEDIUM: 0/4 complete
- [ ] LOW: 0/4 complete

**Risk if not completed:** Production deployment delayed, compliance violations, data breach liability.
