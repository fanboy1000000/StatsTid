# ADR-008: Materialized Path for Organizational Hierarchy

> **Amended by [ADR-038](ADR-038-enhedsspor-unit-hierarchy-model.md) (S102, Enhedsspor).** The `materialized_path` stays at the **Organisation level only** (its 19 consumers are unchanged — ~~they scope by the Organisation subtree~~ superseded, see the next note: no access by subtree); the new deep `units` table derives its level by depth (no path primitive, S100 precedent). ADR-038 D11.

> **Narrowed by [ADR-035](ADR-035-flat-authority-model.md) (S93 to S95): the path says nothing about who may see or do what.** Access to an organisation gives no access to those below it; the organisation must match exactly (`RoleScope.CoversOrg`). The path describes the structure only. **Being admitted to an organisation never opens the rows of one below it.** Some older reads still select by prefix under the organisation the caller asked for. For a caller with an organisation scope they return nothing more, for two reasons that must both stay true: a scope can only name an Organisation, never a MAO (refused when the role is granted), and no Organisation lies below another (S92). A GLOBAL caller may ask for a MAO or the root and gets everything below, which it may see anyway. Write no new ones: compare organisations for equality. The guidance at the end is corrected to match (S158, 2026-12-24, TASK-15805, QUAL-329); the context, decision and rationale are left as they were written.

| Field | Value |
|-------|-------|
| **Status** | approved, narrowed by ADR-035 |
| **Sprint** | S6 |
| **Domains** | Infrastructure, Security |
| **Tags** | organization, hierarchy, materialized-path, postgresql |

## Context
The Danish state requires a multi-org hierarchy: Ministry → Styrelse → Afdeling → Team. Role scopes must efficiently resolve whether a user's org covers a target org (subtree queries). Three approaches were considered: adjacency list only, closure table, materialized path.

## Decision
Use **adjacency list + materialized path** hybrid. Each organization has a `parent_org_id` (adjacency) and a `materialized_path` column (e.g., `/MIN01/STY02/AFD01/`). Subtree queries use `LIKE '/MIN01/%'` with `text_pattern_ops` index.

## Rationale
- The Danish state hierarchy is shallow (3-4 levels) and rarely restructures
- Materialized path enables single-query subtree resolution for scope authorization
- Closure table adds unnecessary complexity for a shallow, stable tree
- `text_pattern_ops` index makes prefix matching efficient in PostgreSQL

## Consequences
- Path must be rebuilt if an org moves in the hierarchy (rare)
- Insertions must compute path from parent
- ~~Scope resolution is O(1) via string prefix matching~~ Scope resolution compares organisations for equality (ADR-035)

## Agent Guidance
- **Never decide access from a path prefix.** A scope covers a target organisation only when the two are the same (a GLOBAL scope covers all): call `RoleScope.CoversOrg`, or the validator `OrgScopeValidator`. *(Corrected S158, 2026-12-24, TASK-15805: this line said to use `targetPath.StartsWith(scopePath)`, which would open every organisation below.)*
- Paths always start and end with `/` (e.g., `/MIN01/STY02/`)
- Index: `CREATE INDEX ... USING btree (materialized_path text_pattern_ops)`
