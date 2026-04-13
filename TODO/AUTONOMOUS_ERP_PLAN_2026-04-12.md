# WISC AI: Autonomous ERP Implementation Plan
**Created:** April 12, 2026  
**Status:** Pending Implementation  
**Estimated Duration:** 6-8 weeks

---

## Phase 1: Foundation for Writes (أساس الكتابة)
**Goal:** Enable AI to safely generate INSERT/UPDATE/DELETE  
**Duration:** 2 weeks  
**Priority:** P0 - Critical

### Tasks

#### P1-1: Extend TableColumn Entity with Constraint Metadata
- **File:** `Src/Entities/TableColumn.cs`
- **Action:** Add properties:
  - `bool IsNullable { get; set; } = true;`
  - `bool IsRequired { get; set; } = false;`
  - `string? DefaultValue { get; set; }`
  - `string? CheckConstraint { get; set; }`
- **Priority:** 🔴 High

#### P1-2: Update DatabaseSchemaReader to Fetch Constraints
- **File:** `Src/Services/DatabaseSchemaReader.cs`
- **Action:** 
  - SQL Server: Fetch `IS_NULLABLE`, `COLUMN_DEFAULT` from `INFORMATION_SCHEMA.COLUMNS`
  - Fetch CHECK constraints from `sys.check_constraints`
  - Oracle: Fetch `NULLABLE`, `DATA_DEFAULT` from `USER_TAB_COLUMNS`
- **Priority:** 🔴 High

#### P1-3: Modify FormatForLlm to Include Constraint Flags
- **File:** `Src/Services/HierarchicalMetadataFetcher.cs` (lines 616-639)
- **Action:** Update column formatting:
  ```csharp
  // Current: - ColumnName (DataType) [PK] [FK]
  // New:     - ColumnName (DataType) [PK] [FK] [NN] [DEF: value]
  ```
- **Priority:** 🔴 High

#### P1-4: Create DmlValidationEngine
- **File:** `Src/DynamicAgents/Rag/DmlValidationEngine.cs`
- **Features:**
  - Validate UPDATE/DELETE have WHERE clause
  - Validate INSERT includes all NOT NULL columns
  - Validate Foreign Key references exist
  - Dry-run capability (generate but don't execute)
- **Priority:** 🔴 High

---

## Phase 2: Transaction Support (دعم المعاملات)
**Goal:** All-or-Nothing execution for multi-step operations  
**Duration:** 2 weeks  
**Priority:** P0 - Critical

### Tasks

#### P2-1: Create ITransactionOrchestrator Interface
- **File:** `Src/DynamicAgents/Rag/Interfaces/ITransactionOrchestrator.cs`
- **Methods:**
  - `BeginTransactionAsync()`
  - `CommitAsync()`
  - `RollbackAsync()`
  - `AddOperationAsync(SqlOperation operation)`
- **Priority:** 🔴 High

#### P2-2: Implement TransactionOrchestrator
- **File:** `Src/DynamicAgents/Rag/TransactionOrchestrator.cs`
- **Features:**
  - DbTransaction wrapper
  - Operation queue management
  - Automatic rollback on failure
- **Priority:** 🔴 High

#### P2-3: Add Compensating Transaction Pattern
- **File:** `Src/DynamicAgents/Rag/CompensatingTransaction.cs`
- **Features:**
  - Record compensating operations for each step
  - Execute compensations on failure
  - Support for long-running operations
- **Priority:** 🔴 High

#### P2-4: Create MultiStepOperation Model
- **File:** `Src/DynamicAgents/Rag/Models/MultiStepOperation.cs`
- **Properties:**
  - OperationId, Steps[], CompensationSteps[], Status
- **Priority:** 🟡 Medium

---

## Phase 3: Security Hardening (تأمين النظام)
**Goal:** Complete audit trail + restricted permissions  
**Duration:** 2 weeks  
**Priority:** P0 - Critical

### Tasks

#### P3-1: Create Database Role Management Service
- **File:** `Src/Services/DatabaseRoleService.cs`
- **Features:**
  - Create restricted DB users (no db_owner)
  - Role-based permissions (AI_READ, AI_WRITE, AI_DELETE)
  - Permission validation before execution
- **Priority:** 🔴 High

#### P3-2: Implement Row-Level Audit Trail
- **File:** `Src/Services/AuditService.cs` (extend)
- **Features:**
  - Before/after snapshots for UPDATE/DELETE
  - Affected row primary keys
  - Change diff calculation
- **Priority:** 🔴 High

#### P3-3: Add Dry-Run Capability for DML
- **File:** `Src/Services/DmlDryRunService.cs`
- **Features:**
  - Simulate DML without execution
  - Return affected row count preview
  - Validation report
- **Priority:** 🔴 High

#### P3-4: Create Permission Matrix
- **File:** `Src/Models/AiPermissionMatrix.cs`
- **Features:**
  - Per-database permission configuration
  - Per-user operation limits
  - Table-level restrictions
- **Priority:** 🔴 High

---

## Phase 4: Full Autonomous ERP (نظام ERP ذكي كامل)
**Goal:** AI manages business operations without human intervention  
**Duration:** 2-3 weeks  
**Priority:** P1 - Important

### Tasks

#### P4-1: Create CommandExecutor Service
- **File:** `Src/Services/CommandExecutor.cs`
- **Features:**
  - Execute INSERT/UPDATE/DELETE
  - Integrate with TransactionOrchestrator
  - Return execution results with audit IDs
- **Priority:** 🟡 Medium

#### P4-2: Integrate TransactionOrchestrator with RagOrchestrator
- **File:** `Src/DynamicAgents/Rag/RagOrchestrator.cs`
- **Action:**
  - Detect multi-step operations from intent
  - Route to TransactionOrchestrator
  - Return transaction ID with results
- **Priority:** 🟡 Medium

#### P4-3: Add Multi-Turn Dialogue for Complex Operations
- **File:** `Src/DynamicAgents/Rag/ComplexOperationDialogue.cs`
- **Features:**
  - Clarifying questions for ambiguous operations
  - Confirmation before destructive operations
  - Progress updates for long operations
- **Priority:** 🟡 Medium

#### P4-4: Create Rollback Dashboard
- **File:** `Src/Controllers/RollbackController.cs`
- **Features:**
  - List failed transactions
  - Manual rollback trigger
  - Compensating operation status
- **Priority:** 🟢 Low

---

## Implementation Order

```
Week 1-2:  Phase 1 (Foundation)
           └── P1-1 → P1-2 → P1-3 → P1-4

Week 3-4:  Phase 2 + Phase 3 (Parallel)
           ├── P2-1 → P2-2 → P2-3
           └── P3-1 → P3-2 → P3-3 → P3-4

Week 5-6:  Phase 4 (Integration)
           └── P4-1 → P4-2 → P4-3 → P4-4

Week 7-8:  Testing & Hardening
           └── Integration tests, Security audit, Load testing
```

---

## Critical Risks & Mitigations

| Risk | Impact | Mitigation |
|------|--------|------------|
| UPDATE without WHERE | 🔴 Data loss | DmlValidationEngine P1-4 |
| Missing NOT NULL columns | 🔴 Failed inserts | Constraint flags in P1-3 |
| No transaction rollback | 🔴 Data inconsistency | TransactionOrchestrator P2 |
| No audit trail | 🔴 Compliance violation | Row-level audit P3-2 |
| db_owner permissions | 🔴 Security breach | Role management P3-1 |

---

## Current Blockers (Pre-Implementation)

1. **ValidationEngine** at `@d:	oolsile.ps1:14-18` completely blocks DML
   - Need to create parallel validation path for writes

2. **TableColumn** entity lacks constraint metadata
   - Migration required for new properties

3. **No transaction infrastructure exists**
   - New service layer required

---

## Success Criteria

- [ ] AI can generate INSERT with all required columns
- [ ] AI can generate UPDATE with mandatory WHERE clause
- [ ] Multi-step operations execute atomically
- [ ] All DML operations have complete audit trail
- [ ] Database user has restricted permissions (not db_owner)
- [ ] Dry-run mode works for all write operations
- [ ] Rollback works for failed transactions

---

## Notes

- **Do NOT** enable DML in production until all P0 tasks complete
- **Test** extensively in staging environment first
- **Audit** all changes with security team
- **Document** AI operation patterns for compliance

---

**Next Action:** Start with P1-1 (TableColumn entity extension)
**Assigned To:** TBD
**Target Start Date:** April 13, 2026
