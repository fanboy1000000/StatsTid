# StatsTid Database Schema

> **GENERATED FILE — do not edit by hand.**
> Produced by `tools/generate_db_schema.py` from `docker/postgres/init.sql`.
> Update the schema in `init.sql`, then run `python tools/generate_db_schema.py`.
> CI fails (`tools/check_docs.py`) if this file drifts from init.sql.

**Total: 78 tables** (57 primary, 21 audit).

---

## schema_migrations

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| migration_id | TEXT | No | PK |  |
| applied_at | TIMESTAMPTZ | No |  | NOW() |
| notes | TEXT | Yes |  |  |

**Constraints:**
- CONSTRAINT schema_migrations_pkey PRIMARY KEY (migration_id)

## event_streams

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| stream_id | TEXT | No | PK |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT event_streams_pkey PRIMARY KEY (stream_id)

## events

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| global_position | BIGSERIAL | No | PK |  |
| event_id | UUID | No | UNIQUE |  |
| stream_id | TEXT | No | FK→event_streams |  |
| stream_version | INT | No |  |  |
| event_type | TEXT | No |  |  |
| data | JSONB | No |  |  |
| occurred_at | TIMESTAMPTZ | No |  |  |
| stored_at | TIMESTAMPTZ | No |  | NOW() |
| actor_id | TEXT | Yes |  |  |
| actor_role | TEXT | Yes |  |  |
| correlation_id | UUID | Yes |  |  |

**Constraints:**
- CONSTRAINT events_pkey PRIMARY KEY (global_position)
- CONSTRAINT events_event_id_key UNIQUE (event_id)
- CONSTRAINT events_stream_id_stream_version_key UNIQUE (stream_id, stream_version)
- CONSTRAINT events_stream_id_fkey FOREIGN KEY (stream_id) REFERENCES event_streams(stream_id)

**Indexes:**
- `idx_events_stream_id` on (stream_id)
- `idx_events_event_type` on (event_type)
- `idx_events_occurred_at` on (occurred_at)
- `idx_events_stream_type_version` on (stream_id, event_type, stream_version DESC)
- `idx_events_actor_id` on (actor_id)
- `idx_events_correlation_id` on (correlation_id)

## outbox_events

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| outbox_id | BIGSERIAL | No | PK |  |
| service_id | TEXT | No |  |  |
| stream_id | TEXT | No |  |  |
| event_id | UUID | No | UNIQUE |  |
| event_type | TEXT | No |  |  |
| event_payload | JSONB | No |  |  |
| correlation_id | TEXT | Yes |  |  |
| actor_id | TEXT | Yes |  |  |
| actor_role | TEXT | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| published_at | TIMESTAMPTZ | Yes |  |  |
| stream_version | INT | Yes |  |  |
| attempts | INT | No |  | 0 |
| last_error | TEXT | Yes |  |  |
| last_attempt_at | TIMESTAMPTZ | Yes |  |  |

**Constraints:**
- CONSTRAINT outbox_events_pkey PRIMARY KEY (outbox_id)
- CONSTRAINT outbox_events_event_id_key UNIQUE (event_id)

**Indexes:**
- `idx_outbox_unpublished` on (service_id, outbox_id) WHERE published_at IS NULL
- `idx_outbox_attempts` on (service_id, attempts, last_attempt_at) WHERE published_at IS NULL AND attempts > 0
- `idx_outbox_stream` on (stream_id, outbox_id) WHERE published_at IS NULL

## outbox_messages

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| message_id | UUID | No | PK | gen_random_uuid() |
| destination | TEXT | No |  |  |
| payload | JSONB | No |  |  |
| status | TEXT | No |  | 'pending' |
| attempt_count | INT | No |  | 0 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| last_attempt_at | TIMESTAMPTZ | Yes |  |  |
| delivered_at | TIMESTAMPTZ | Yes |  |  |
| error_message | TEXT | Yes |  |  |
| idempotency_token | UUID | Yes | UNIQUE |  |

**Constraints:**
- CONSTRAINT outbox_messages_pkey PRIMARY KEY (message_id)
- CONSTRAINT outbox_messages_idempotency_token_key UNIQUE (idempotency_token)

**Indexes:**
- `idx_outbox_status` on (status)
- `idx_outbox_created_at` on (created_at)
- `idx_outbox_destination_status` on (destination, status)

## orchestrator_tasks

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| task_id | UUID | No | PK | gen_random_uuid() |
| task_type | TEXT | No |  |  |
| status | TEXT | No |  | 'pending' |
| input_data | JSONB | Yes |  |  |
| output_data | JSONB | Yes |  |  |
| assigned_agent | TEXT | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| started_at | TIMESTAMPTZ | Yes |  |  |
| completed_at | TIMESTAMPTZ | Yes |  |  |
| error_message | TEXT | Yes |  |  |

**Constraints:**
- CONSTRAINT orchestrator_tasks_pkey PRIMARY KEY (task_id)

**Indexes:**
- `idx_orch_tasks_status` on (status)

## rule_versions

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| rule_id | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| rule_name | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT rule_versions_pkey PRIMARY KEY (rule_id, ok_version, agreement_code)

## wage_type_mappings

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| mapping_id | UUID | No |  | gen_random_uuid() |
| time_type | TEXT | No |  |  |
| wage_type | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| position | TEXT | No |  | '' |
| description | TEXT | Yes |  |  |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT wage_type_mappings_wage_type_check CHECK (wage_type ~ '\S')
- CONSTRAINT wage_type_mappings_pkey PRIMARY KEY (mapping_id)
- CONSTRAINT wage_type_mappings_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT wage_type_mappings_no_overlap EXCLUDE USING gist (time_type WITH =, ok_version WITH =, agreement_code WITH =, position WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_wtm_natural_key_open` (UNIQUE) on (time_type, ok_version, agreement_code, position) WHERE effective_to IS NULL
- `idx_wtm_natural_key_history` (UNIQUE) on (time_type, ok_version, agreement_code, position, effective_from)

## audit_log

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| log_id | BIGSERIAL | No | PK |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |
| actor_id | TEXT | Yes |  |  |
| actor_role | TEXT | Yes |  |  |
| action | TEXT | No |  |  |
| resource | TEXT | No |  |  |
| resource_id | TEXT | Yes |  |  |
| correlation_id | UUID | Yes |  |  |
| http_method | TEXT | Yes |  |  |
| http_path | TEXT | Yes |  |  |
| http_status | INT | Yes |  |  |
| result | TEXT | No |  | 'success' |
| details | JSONB | Yes |  |  |
| ip_address | TEXT | Yes |  |  |

**Constraints:**
- CONSTRAINT audit_log_pkey PRIMARY KEY (log_id)

**Indexes:**
- `idx_audit_log_actor` on (actor_id)
- `idx_audit_log_correlation` on (correlation_id)
- `idx_audit_log_timestamp` on (timestamp)

## organizations

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| org_id | TEXT | No | PK |  |
| org_name | TEXT | No |  |  |
| org_type | TEXT | No |  |  |
| parent_org_id | TEXT | Yes | FK→organizations |  |
| materialized_path | TEXT | No |  |  |
| agreement_code | TEXT | No |  | 'AC' |
| ok_version | TEXT | No |  | 'OK24' |
| is_active | BOOLEAN | No |  | TRUE |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT organizations_org_type_check CHECK (org_type IN ('MAO', 'ORGANISATION'))
- CONSTRAINT organizations_pkey PRIMARY KEY (org_id)
- CONSTRAINT organizations_parent_org_id_fkey FOREIGN KEY (parent_org_id) REFERENCES organizations(org_id)

**Indexes:**
- `idx_org_parent` on (parent_org_id)
- `idx_org_path` on (materialized_path text_pattern_ops)
- `idx_org_type` on (org_type)

## units

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| unit_id | UUID | No | PK | gen_random_uuid() |
| organisation_id | TEXT | No | FK→organizations |  |
| parent_unit_id | UUID | Yes | FK→units |  |
| type | TEXT | No |  |  |
| name | TEXT | No |  |  |
| deleted_at | TIMESTAMPTZ | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT units_type_check CHECK (type IN ('direktion','omrade','kontor','team','enhed'))
- CONSTRAINT units_pkey PRIMARY KEY (unit_id)
- CONSTRAINT units_organisation_id_fkey FOREIGN KEY (organisation_id) REFERENCES organizations(org_id)
- CONSTRAINT units_parent_unit_id_fkey FOREIGN KEY (parent_unit_id) REFERENCES units(unit_id)

**Indexes:**
- `idx_units_active_name` (UNIQUE) on (organisation_id, COALESCE(parent_unit_id, '00000000-0000-0000-0000-000000000000'::uuid), lower(name)) WHERE deleted_at IS NULL
- `idx_units_org` on (organisation_id)
- `idx_units_parent` on (parent_unit_id)

## users

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| user_id | TEXT | No | PK |  |
| username | TEXT | No | UNIQUE |  |
| password_hash | TEXT | No |  |  |
| display_name | TEXT | No |  |  |
| email | TEXT | Yes |  |  |
| primary_org_id | TEXT | No | FK→organizations |  |
| unit_id | UUID | Yes | FK→units |  |
| agreement_code | TEXT | No |  | 'AC' |
| ok_version | TEXT | No |  | 'OK24' |
| employment_category | TEXT | No |  | 'Standard' |
| is_active | BOOLEAN | No |  | TRUE |
| employment_end_date | DATE | Yes |  |  |
| end_date_deactivated | BOOLEAN | No |  | FALSE |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |
| birth_date | DATE | Yes |  |  |
| employment_start_date | DATE | Yes |  |  |

**Constraints:**
- CONSTRAINT users_pkey PRIMARY KEY (user_id)
- CONSTRAINT users_username_key UNIQUE (username)
- CONSTRAINT users_primary_org_id_fkey FOREIGN KEY (primary_org_id) REFERENCES organizations(org_id)
- CONSTRAINT users_unit_id_fkey FOREIGN KEY (unit_id) REFERENCES units(unit_id)
- CONSTRAINT users_employment_window_check CHECK (employment_start_date IS NULL OR employment_end_date IS NULL OR employment_end_date >= employment_start_date)

**Indexes:**
- `idx_users_org` on (primary_org_id)
- `idx_users_username` on (username)
- `idx_users_unit` on (unit_id)

## employee_profiles

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| profile_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No | FK→users |  |
| part_time_fraction | NUMERIC(4,3) | No |  | 1.000 |
| position | TEXT | Yes |  |  |
| effective_from | DATE | No |  | '0001-01-01' |
| effective_to | DATE | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |
| employment_category | TEXT | No |  |  |

**Constraints:**
- CONSTRAINT employee_profiles_pkey PRIMARY KEY (profile_id)
- CONSTRAINT employee_profiles_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT employee_profiles_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT employee_profiles_no_overlap EXCLUDE USING gist (employee_id WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_employee_profiles_live` (UNIQUE) on (employee_id) WHERE effective_to IS NULL
- `idx_employee_profiles_history` (UNIQUE) on (employee_id, effective_from)

## employee_profile_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| profile_id | UUID | No |  |  |
| employee_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT employee_profile_audit_action_check CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED'))
- CONSTRAINT employee_profile_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_employee_profile_audit_profile_id` on (profile_id)
- `idx_employee_profile_audit_employee_id` on (employee_id)

## unit_leaders

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| unit_id | UUID | No | FK→units |  |
| user_id | TEXT | No | FK→users |  |

**Constraints:**
- CONSTRAINT unit_leaders_pkey PRIMARY KEY (unit_id, user_id)
- CONSTRAINT unit_leaders_unit_id_fkey FOREIGN KEY (unit_id) REFERENCES units(unit_id) ON DELETE CASCADE
- CONSTRAINT unit_leaders_user_id_fkey FOREIGN KEY (user_id) REFERENCES users(user_id) ON DELETE CASCADE

**Indexes:**
- `idx_unit_leaders_user` on (user_id)

## user_agreement_codes

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| assignment_id | UUID | No | PK |  |
| user_id | TEXT | No | FK→users |  |
| agreement_code | TEXT | No |  |  |
| effective_from | DATE | No |  | '0001-01-01' |
| effective_to | DATE | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT user_agreement_codes_pkey PRIMARY KEY (assignment_id)
- CONSTRAINT user_agreement_codes_user_id_fkey FOREIGN KEY (user_id) REFERENCES users(user_id)
- CONSTRAINT user_agreement_codes_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT user_agreement_codes_no_overlap EXCLUDE USING gist (user_id WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_user_agreement_codes_live` (UNIQUE) on (user_id) WHERE effective_to IS NULL
- `idx_user_agreement_codes_history` (UNIQUE) on (user_id, effective_from)

## user_agreement_codes_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| assignment_id | UUID | No |  |  |
| user_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| audit_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT user_agreement_codes_audit_action_check CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED'))
- CONSTRAINT user_agreement_codes_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_user_agreement_codes_audit_assignment_id` on (assignment_id)
- `idx_user_agreement_codes_audit_user_id` on (user_id)

## user_organisations

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| assignment_id | UUID | No | PK |  |
| user_id | TEXT | No | FK→users |  |
| org_id | TEXT | No | FK→organizations |  |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT user_organisations_pkey PRIMARY KEY (assignment_id)
- CONSTRAINT user_organisations_user_id_fkey FOREIGN KEY (user_id) REFERENCES users(user_id)
- CONSTRAINT user_organisations_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)
- CONSTRAINT user_organisations_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT user_organisations_no_overlap EXCLUDE USING gist (user_id WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_user_organisations_live` (UNIQUE) on (user_id) WHERE effective_to IS NULL
- `idx_user_organisations_history` (UNIQUE) on (user_id, effective_from)

## user_organisations_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| assignment_id | UUID | No |  |  |
| user_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| audit_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT user_organisations_audit_action_check CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED'))
- CONSTRAINT user_organisations_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_user_organisations_audit_assignment_id` on (assignment_id)
- `idx_user_organisations_audit_user_id` on (user_id)

## users_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| user_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| audit_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT users_audit_action_check CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED'))
- CONSTRAINT users_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_users_audit_user_id` on (user_id)
- `idx_users_audit_at` on (audit_at)

## roles

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| role_id | TEXT | No | PK |  |
| role_name | TEXT | No |  |  |
| description | TEXT | Yes |  |  |
| hierarchy_level | INT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT roles_pkey PRIMARY KEY (role_id)

## role_assignments

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| assignment_id | UUID | No | PK | gen_random_uuid() |
| user_id | TEXT | No | FK→users |  |
| role_id | TEXT | No | FK→roles |  |
| org_id | TEXT | Yes | FK→organizations |  |
| scope_type | TEXT | No |  |  |
| assigned_by | TEXT | No |  |  |
| assigned_at | TIMESTAMPTZ | No |  | NOW() |
| expires_at | TIMESTAMPTZ | Yes |  |  |
| is_active | BOOLEAN | No |  | TRUE |

**Constraints:**
- CONSTRAINT role_assignments_scope_type_check CHECK (scope_type IN ('GLOBAL', 'ORG_ONLY'))
- CONSTRAINT role_assignments_pkey PRIMARY KEY (assignment_id)
- CONSTRAINT role_assignments_user_id_role_id_org_id_key UNIQUE (user_id, role_id, org_id)
- CONSTRAINT role_assignments_user_id_fkey FOREIGN KEY (user_id) REFERENCES users(user_id)
- CONSTRAINT role_assignments_role_id_fkey FOREIGN KEY (role_id) REFERENCES roles(role_id)
- CONSTRAINT role_assignments_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)
- CONSTRAINT role_assignments_global_scope_shape CHECK ((scope_type = 'GLOBAL') = (org_id IS NULL))
- CONSTRAINT role_assignments_global_admin_requires_global CHECK (role_id <> 'GLOBAL_ADMIN' OR scope_type = 'GLOBAL')

**Indexes:**
- `idx_role_assignments_user` on (user_id)
- `idx_role_assignments_org` on (org_id)
- `idx_role_assignments_role` on (role_id)

## role_assignment_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| assignment_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| details | JSONB | Yes |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT role_assignment_audit_action_check CHECK (action IN ('GRANTED', 'REVOKED', 'EXPIRED', 'MODIFIED'))
- CONSTRAINT role_assignment_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_role_audit_assignment` on (assignment_id)

## local_configurations

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| config_id | UUID | No | PK | gen_random_uuid() |
| org_id | TEXT | No | FK→organizations |  |
| config_area | TEXT | No |  |  |
| config_key | TEXT | No |  |  |
| config_value | JSONB | No |  |  |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| version | INT | No |  | 1 |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| created_by | TEXT | No |  |  |
| approved_by | TEXT | Yes |  |  |
| approved_at | TIMESTAMPTZ | Yes |  |  |
| is_active | BOOLEAN | No |  | TRUE |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT local_configurations_config_area_check CHECK (config_area IN ( 'WORKING_TIME', 'FLEX_RULES', 'ORG_STRUCTURE', 'LOCAL_AGREEMENT', 'OPERATIONAL' ))
- CONSTRAINT local_configurations_pkey PRIMARY KEY (config_id)
- CONSTRAINT local_configurations_org_id_config_area_config_key_effectiv_key UNIQUE (org_id, config_area, config_key, effective_from, agreement_code, ok_version)
- CONSTRAINT local_configurations_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)

**Indexes:**
- `idx_local_config_org` on (org_id)
- `idx_local_config_area` on (config_area)

## local_configuration_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| config_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| previous_value | JSONB | Yes |  |  |
| new_value | JSONB | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT local_configuration_audit_action_check CHECK (action IN ( 'CREATED', 'MODIFIED', 'DEACTIVATED', 'APPROVED', 'DROPPED_DUPLICATE_AT_MIGRATION', 'DROPPED_INFORMATIONAL', 'DROPPED_UNKNOWN_KEY', 'MIGRATED_FROM_LEGACY' ))
- CONSTRAINT local_configuration_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_local_config_audit_config` on (config_id)

## local_agreement_profiles

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| profile_id | UUID | No | PK | gen_random_uuid() |
| org_id | TEXT | No | FK→organizations |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| weekly_norm_hours | NUMERIC(5,2) | Yes |  |  |
| max_overtime_hours_per_period | NUMERIC(6,2) | Yes |  |  |
| overtime_requires_pre_approval | BOOLEAN | Yes |  |  |
| flex_settlement_period | TEXT | Yes |  |  |
| flex_cap_test_period | TEXT | Yes |  |  |
| flex_plus_cap_hours | NUMERIC(6,2) | Yes |  |  |
| flex_minus_cap_hours | NUMERIC(6,2) | Yes |  |  |
| flex_daily_credit_cap_hours | NUMERIC(5,2) | Yes |  |  |
| flex_above_cap_action | TEXT | Yes |  |  |
| flex_leaving_action | TEXT | Yes |  |  |
| office_hours_mon_start | TIME | Yes |  |  |
| office_hours_mon_end | TIME | Yes |  |  |
| office_hours_tue_start | TIME | Yes |  |  |
| office_hours_tue_end | TIME | Yes |  |  |
| office_hours_wed_start | TIME | Yes |  |  |
| office_hours_wed_end | TIME | Yes |  |  |
| office_hours_thu_start | TIME | Yes |  |  |
| office_hours_thu_end | TIME | Yes |  |  |
| office_hours_fri_start | TIME | Yes |  |  |
| office_hours_fri_end | TIME | Yes |  |  |
| paid_absence_credit_basis | TEXT | Yes |  |  |
| created_by | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT local_agreement_profiles_flex_settlement_period_check CHECK (flex_settlement_period IN ('MONTH'))
- CONSTRAINT local_agreement_profiles_flex_cap_test_period_check CHECK (flex_cap_test_period IN ('MONTH'))
- CONSTRAINT local_agreement_profiles_flex_plus_cap_hours_check CHECK (flex_plus_cap_hours >= 0)
- CONSTRAINT local_agreement_profiles_flex_minus_cap_hours_check CHECK (flex_minus_cap_hours >= 0)
- CONSTRAINT local_agreement_profiles_flex_daily_credit_cap_hours_check CHECK (flex_daily_credit_cap_hours >= 0)
- CONSTRAINT local_agreement_profiles_flex_above_cap_action_check CHECK (flex_above_cap_action IN ('FORFEIT', 'PAY_1_1'))
- CONSTRAINT local_agreement_profiles_flex_leaving_action_check CHECK (flex_leaving_action IN ('FORFEIT_POSITIVE_RECORD_NEGATIVE'))
- CONSTRAINT local_agreement_profiles_paid_absence_credit_basis_check CHECK (paid_absence_credit_basis IN ('PARAGRAPH_7_NR_2', 'OFFICE_HOURS'))
- CONSTRAINT local_agreement_profiles_office_hours_mon_check CHECK ((office_hours_mon_start IS NULL AND office_hours_mon_end IS NULL) OR (office_hours_mon_start IS NOT NULL AND office_hours_mon_end IS NOT NULL AND office_hours_mon_start < office_hours_mon_end))
- CONSTRAINT local_agreement_profiles_office_hours_tue_check CHECK ((office_hours_tue_start IS NULL AND office_hours_tue_end IS NULL) OR (office_hours_tue_start IS NOT NULL AND office_hours_tue_end IS NOT NULL AND office_hours_tue_start < office_hours_tue_end))
- CONSTRAINT local_agreement_profiles_office_hours_wed_check CHECK ((office_hours_wed_start IS NULL AND office_hours_wed_end IS NULL) OR (office_hours_wed_start IS NOT NULL AND office_hours_wed_end IS NOT NULL AND office_hours_wed_start < office_hours_wed_end))
- CONSTRAINT local_agreement_profiles_office_hours_thu_check CHECK ((office_hours_thu_start IS NULL AND office_hours_thu_end IS NULL) OR (office_hours_thu_start IS NOT NULL AND office_hours_thu_end IS NOT NULL AND office_hours_thu_start < office_hours_thu_end))
- CONSTRAINT local_agreement_profiles_office_hours_fri_check CHECK ((office_hours_fri_start IS NULL AND office_hours_fri_end IS NULL) OR (office_hours_fri_start IS NOT NULL AND office_hours_fri_end IS NOT NULL AND office_hours_fri_start < office_hours_fri_end))
- CONSTRAINT local_agreement_profiles_pkey PRIMARY KEY (profile_id)
- CONSTRAINT local_agreement_profiles_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)
- CONSTRAINT local_agreement_profiles_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT local_agreement_profiles_no_overlap EXCLUDE USING gist (org_id WITH =, agreement_code WITH =, ok_version WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `uq_local_agreement_profile_active` (UNIQUE) on (org_id, agreement_code, ok_version) WHERE effective_to IS NULL
- `idx_local_agreement_profile_org` on (org_id)
- `idx_local_agreement_profile_history` on (org_id, agreement_code, ok_version, effective_from DESC)

## local_agreement_profile_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| profile_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| delta_jsonb | JSONB | No |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT local_agreement_profile_audit_pkey PRIMARY KEY (audit_id)
- CONSTRAINT local_agreement_profile_audit_action_check CHECK (action IN ('CREATED', 'MODIFIED', 'SUPERSEDED', 'DEACTIVATED', 'MIGRATED_FROM_LEGACY'))

**Indexes:**
- `idx_local_profile_audit_profile` on (profile_id)

## customary_days

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| custom_id | UUID | No | PK | gen_random_uuid() |
| org_id | TEXT | No | FK→organizations |  |
| agreement_code | TEXT | Yes |  |  |
| recurring_month | SMALLINT | Yes |  |  |
| recurring_day | SMALLINT | Yes |  |  |
| single_date | DATE | Yes |  |  |
| kind | TEXT | No |  |  |
| part | TEXT | No |  |  |
| part_from_time | TIME | Yes |  |  |
| part_hours | NUMERIC(4,2) | Yes |  |  |
| paid_mode | TEXT | Yes |  |  |
| status | TEXT | No |  | 'ACTIVE' |
| valid_from | DATE | No |  |  |
| valid_to | DATE | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_by | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT customary_days_recurring_month_check CHECK (recurring_month BETWEEN 1 AND 12)
- CONSTRAINT customary_days_recurring_day_check CHECK (recurring_day BETWEEN 1 AND 31)
- CONSTRAINT customary_days_kind_check CHECK (kind IN ('PAID_DAY_OFF', 'CLOSURE_DAY'))
- CONSTRAINT customary_days_part_check CHECK (part IN ('WHOLE_DAY', 'FROM_TIME', 'HOURS'))
- CONSTRAINT customary_days_part_hours_positive_check CHECK (part_hours > 0)
- CONSTRAINT customary_days_paid_mode_vocabulary_check CHECK (paid_mode IN ('GIVEN_TO_ALL', 'ON_REQUEST'))
- CONSTRAINT customary_days_status_check CHECK (status IN ('ACTIVE', 'VOIDED'))
- CONSTRAINT customary_days_one_day_form_check CHECK ( (single_date IS NOT NULL AND recurring_month IS NULL AND recurring_day IS NULL) OR (single_date IS NULL AND recurring_month IS NOT NULL AND recurring_day IS NOT NULL))
- CONSTRAINT customary_days_part_from_time_check CHECK ((part = 'FROM_TIME') = (part_from_time IS NOT NULL))
- CONSTRAINT customary_days_part_hours_check CHECK ((part = 'HOURS') = (part_hours IS NOT NULL))
- CONSTRAINT customary_days_paid_mode_check CHECK ((kind = 'PAID_DAY_OFF') = (paid_mode IS NOT NULL))
- CONSTRAINT customary_days_valid_to_check CHECK (valid_to IS NULL OR valid_to > valid_from)
- CONSTRAINT customary_days_pkey PRIMARY KEY (custom_id)
- CONSTRAINT customary_days_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)
- CONSTRAINT customary_days_single_no_overlap EXCLUDE USING gist (org_id WITH =, (COALESCE(agreement_code, '*')) WITH =, single_date WITH =, daterange(valid_from, valid_to, '[)') WITH &&) WHERE (status = 'ACTIVE' AND single_date IS NOT NULL)
- CONSTRAINT customary_days_recurring_no_overlap EXCLUDE USING gist (org_id WITH =, (COALESCE(agreement_code, '*')) WITH =, recurring_month WITH =, recurring_day WITH =, daterange(valid_from, valid_to, '[)') WITH &&) WHERE (status = 'ACTIVE' AND single_date IS NULL)

**Indexes:**
- `idx_customary_days_org` on (org_id)

## customary_days_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| custom_id | UUID | No |  |  |
| org_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT customary_days_audit_action_check CHECK (action IN ('CREATED', 'WITHDRAWN', 'REINSTATED', 'VOIDED'))
- CONSTRAINT customary_days_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_customary_days_audit_custom` on (custom_id)

## employee_hr_facts

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| facts_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No | FK→users |  |
| overtime_regime | TEXT | Yes |  |  |
| on_flex_scheme | BOOLEAN | Yes |  |  |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| status | TEXT | No |  | 'ACTIVE' |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT employee_hr_facts_overtime_regime_check CHECK (overtime_regime IN ('OVERTIME', 'EXEMPT', 'CONTRACTUAL', 'DISCRETIONARY', 'NONE'))
- CONSTRAINT employee_hr_facts_status_check CHECK (status IN ('ACTIVE', 'VOIDED'))
- CONSTRAINT employee_hr_facts_pkey PRIMARY KEY (facts_id)
- CONSTRAINT employee_hr_facts_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT employee_hr_facts_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT employee_hr_facts_no_overlap EXCLUDE USING gist (employee_id WITH =, daterange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'ACTIVE')

**Indexes:**
- `idx_employee_hr_facts_live` (UNIQUE) on (employee_id) WHERE effective_to IS NULL AND status = 'ACTIVE'
- `idx_employee_hr_facts_history` (UNIQUE) on (employee_id, effective_from) WHERE status = 'ACTIVE'

## employee_hr_facts_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| facts_id | UUID | No |  |  |
| employee_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT employee_hr_facts_audit_action_check CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED','VOIDED','REPLACED'))
- CONSTRAINT employee_hr_facts_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_employee_hr_facts_audit_facts` on (facts_id)
- `idx_employee_hr_facts_audit_employee` on (employee_id)

## flex_cap_exceptions

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| exception_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No | FK→users |  |
| year | INT | No |  |  |
| month | INT | No |  |  |
| status | TEXT | No |  | 'ACTIVE' |
| decided_by | TEXT | No |  |  |
| decided_via | TEXT | No |  |  |
| decided_at | TIMESTAMPTZ | No |  | NOW() |
| revoked_by | TEXT | Yes |  |  |
| revoked_via | TEXT | Yes |  |  |
| revoked_at | TIMESTAMPTZ | Yes |  |  |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT flex_cap_exceptions_status_check CHECK (status IN ('ACTIVE', 'REVOKED'))
- CONSTRAINT flex_cap_exceptions_decided_via_check CHECK (decided_via IN ('HR_SCOPE', 'MANAGER_PATH'))
- CONSTRAINT flex_cap_exceptions_revoked_via_check CHECK (revoked_via IN ('HR_SCOPE', 'MANAGER_PATH'))
- CONSTRAINT flex_cap_exceptions_month_range CHECK (year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12)
- CONSTRAINT flex_cap_exceptions_revoke_paired CHECK ( (status = 'ACTIVE' AND revoked_by IS NULL AND revoked_via IS NULL AND revoked_at IS NULL) OR (status = 'REVOKED' AND revoked_by IS NOT NULL AND revoked_via IS NOT NULL AND revoked_at IS NOT NULL))
- CONSTRAINT flex_cap_exceptions_pkey PRIMARY KEY (exception_id)
- CONSTRAINT flex_cap_exceptions_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)

**Indexes:**
- `idx_flex_cap_exceptions_active` (UNIQUE) on (employee_id, year, month) WHERE status = 'ACTIVE'

## approval_periods

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| period_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No |  |  |
| org_id | TEXT | No | FK→organizations |  |
| period_start | DATE | No |  |  |
| period_end | DATE | No |  |  |
| period_type | TEXT | No |  |  |
| status | TEXT | No |  | 'DRAFT' |
| submitted_at | TIMESTAMPTZ | Yes |  |  |
| submitted_by | TEXT | Yes |  |  |
| approved_by | TEXT | Yes |  |  |
| approved_at | TIMESTAMPTZ | Yes |  |  |
| rejection_reason | TEXT | Yes |  |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| version | BIGINT | No |  | 1 |
| blank_weekdays | DATE[] | No |  | '{}' |
| employee_approved_at | TIMESTAMPTZ | Yes |  |  |
| employee_approved_by | TEXT | Yes |  |  |
| employee_deadline | DATE | Yes |  |  |
| manager_deadline | DATE | Yes |  |  |
| designated_approver_id | TEXT | Yes |  |  |
| approval_method | TEXT | Yes |  | 'PRE_REPORTING_LINE' |

**Constraints:**
- CONSTRAINT approval_periods_period_type_check CHECK (period_type IN ('WEEKLY', 'MONTHLY'))
- CONSTRAINT approval_periods_pkey PRIMARY KEY (period_id)
- CONSTRAINT approval_periods_employee_id_period_start_period_end_key UNIQUE (employee_id, period_start, period_end)
- CONSTRAINT approval_periods_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)
- CONSTRAINT approval_periods_status_check CHECK (status IN ('DRAFT', 'EMPLOYEE_APPROVED', 'SUBMITTED', 'APPROVED', 'REJECTED'))
- CONSTRAINT approval_periods_approval_method_check CHECK (approval_method IN ('DESIGNATED_MANAGER', 'ORG_SCOPE_FALLBACK', 'ACTING_MANAGER', 'PRE_REPORTING_LINE', 'UNIT_LEADER', 'UNIT_LEADER_VIKAR'))

**Indexes:**
- `idx_approval_employee` on (employee_id)
- `idx_approval_org` on (org_id)
- `idx_approval_status` on (status)
- `idx_approval_period` on (period_start, period_end)
- `idx_approval_employee_period_end` on (employee_id, period_end DESC)

## approval_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| period_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| comment | TEXT | Yes |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT approval_audit_action_check CHECK (action IN ('CREATED', 'SUBMITTED', 'APPROVED', 'REJECTED', 'REOPENED'))
- CONSTRAINT approval_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_approval_audit_period` on (period_id)

## projects

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| project_id | UUID | No | PK | gen_random_uuid() |
| org_id | TEXT | No | FK→organizations |  |
| project_code | TEXT | No |  |  |
| project_name | TEXT | No |  |  |
| is_active | BOOLEAN | No |  | TRUE |
| sort_order | INT | No |  | 0 |
| created_by | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT projects_pkey PRIMARY KEY (project_id)
- CONSTRAINT projects_org_id_project_code_key UNIQUE (org_id, project_code)
- CONSTRAINT projects_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)

**Indexes:**
- `idx_projects_org` on (org_id)

## user_project_selections

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No |  |  |
| project_id | UUID | No | FK→projects |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| sort_order | INT | No |  | 0 |

**Constraints:**
- CONSTRAINT user_project_selections_pkey PRIMARY KEY (employee_id, project_id)
- CONSTRAINT user_project_selections_project_id_fkey FOREIGN KEY (project_id) REFERENCES projects(project_id)

**Indexes:**
- `idx_user_project_sel_employee` on (employee_id)

## absence_type_visibility

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| id | UUID | No | PK | gen_random_uuid() |
| org_id | TEXT | No | FK→organizations |  |
| absence_type | TEXT | No |  |  |
| is_hidden | BOOLEAN | No |  | FALSE |
| set_by | TEXT | No |  |  |
| set_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT absence_type_visibility_pkey PRIMARY KEY (id)
- CONSTRAINT absence_type_visibility_org_id_absence_type_key UNIQUE (org_id, absence_type)
- CONSTRAINT absence_type_visibility_org_id_fkey FOREIGN KEY (org_id) REFERENCES organizations(org_id)

**Indexes:**
- `idx_absence_vis_org` on (org_id)

## positions

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| position_code | TEXT | No | PK |  |
| display_label | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| is_active | BOOLEAN | No |  | true |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT positions_pkey PRIMARY KEY (position_code)

## agreement_configs

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| config_id | UUID | No | PK | gen_random_uuid() |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| status | TEXT | No |  | 'DRAFT' |
| weekly_norm_hours | DECIMAL | No |  |  |
| norm_model | TEXT | No |  | 'WEEKLY_HOURS' |
| annual_norm_hours | DECIMAL | No |  | 1924 |
| has_overtime | BOOLEAN | No |  |  |
| has_merarbejde | BOOLEAN | No |  |  |
| evening_supplement_enabled | BOOLEAN | No |  | FALSE |
| night_supplement_enabled | BOOLEAN | No |  | FALSE |
| weekend_supplement_enabled | BOOLEAN | No |  | FALSE |
| holiday_supplement_enabled | BOOLEAN | No |  | FALSE |
| evening_start | INT | No |  | 17 |
| evening_end | INT | No |  | 23 |
| night_start | INT | No |  | 23 |
| night_end | INT | No |  | 6 |
| evening_rate | DECIMAL | No |  | 1.25 |
| night_rate | DECIMAL | No |  | 1.50 |
| weekend_saturday_rate | DECIMAL | No |  | 1.50 |
| weekend_sunday_rate | DECIMAL | No |  | 2.0 |
| holiday_rate | DECIMAL | No |  | 2.0 |
| on_call_duty_enabled | BOOLEAN | No |  | FALSE |
| on_call_duty_rate | DECIMAL | No |  | 0.33 |
| call_in_work_enabled | BOOLEAN | No |  | FALSE |
| call_in_minimum_hours | DECIMAL | No |  | 3.0 |
| call_in_rate | DECIMAL | No |  | 1.0 |
| travel_time_enabled | BOOLEAN | No |  | FALSE |
| working_travel_rate | DECIMAL | No |  | 1.0 |
| non_working_travel_rate | DECIMAL | No |  | 0.5 |
| max_daily_hours | DECIMAL | No |  | 13.0 |
| minimum_rest_hours | DECIMAL | No |  | 11.0 |
| rest_period_derogation_allowed | BOOLEAN | No |  | FALSE |
| weekly_max_hours_reference_period | INT | No |  | 17 |
| voluntary_unsocial_hours_allowed | BOOLEAN | No |  | TRUE |
| default_compensation_model | TEXT | No |  | 'AFSPADSERING' |
| employee_compensation_choice | BOOLEAN | No |  | FALSE |
| max_overtime_hours_per_period | DECIMAL | No |  | 0 |
| overtime_requires_pre_approval | BOOLEAN | No |  | FALSE |
| created_by | TEXT | No |  | 'SYSTEM_SEED' |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |
| published_at | TIMESTAMPTZ | Yes |  |  |
| archived_at | TIMESTAMPTZ | Yes |  |  |
| applies_from | DATE | No |  |  |
| cloned_from_id | UUID | Yes | FK→agreement_configs |  |
| description | TEXT | Yes |  |  |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT agreement_configs_status_check CHECK (status IN ('DRAFT', 'ACTIVE', 'ARCHIVED'))
- CONSTRAINT agreement_configs_pkey PRIMARY KEY (config_id)
- CONSTRAINT agreement_configs_cloned_from_id_fkey FOREIGN KEY (cloned_from_id) REFERENCES agreement_configs(config_id)
- CONSTRAINT agreement_configs_default_compensation_model_check CHECK (default_compensation_model IN ('AFSPADSERING', 'UDBETALING'))

**Indexes:**
- `idx_agreement_configs_active` (UNIQUE) on (agreement_code, ok_version) WHERE status = 'ACTIVE'
- `idx_agreement_configs_code_version` on (agreement_code, ok_version)
- `idx_agreement_configs_status` on (status)

## agreement_config_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| config_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT agreement_config_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'PUBLISHED', 'ARCHIVED', 'CLONED'))
- CONSTRAINT agreement_config_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_agreement_config_audit_config` on (config_id)

## compensatory_rest

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No |  |  |
| source_date | DATE | No |  |  |
| compensatory_date | DATE | Yes |  |  |
| hours | DECIMAL | No |  |  |
| status | TEXT | No |  | 'PENDING' |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT compensatory_rest_status_check CHECK (status IN ('PENDING', 'GRANTED', 'EXPIRED'))
- CONSTRAINT compensatory_rest_pkey PRIMARY KEY (id)

**Indexes:**
- `idx_compensatory_rest_employee` on (employee_id)
- `idx_compensatory_rest_status` on (status)

## position_override_configs

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| override_id | UUID | No | PK | gen_random_uuid() |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| position_code | TEXT | No | FK→positions |  |
| status | TEXT | No |  | 'ACTIVE' |
| weekly_norm_hours | DECIMAL | Yes |  |  |
| applies_from | DATE | No |  |  |
| created_by | TEXT | No |  | 'SYSTEM_SEED' |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |
| description | TEXT | Yes |  |  |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT position_override_configs_status_check CHECK (status IN ('ACTIVE', 'INACTIVE'))
- CONSTRAINT position_override_configs_pkey PRIMARY KEY (override_id)
- CONSTRAINT position_override_configs_position_code_fkey FOREIGN KEY (position_code) REFERENCES positions(position_code)

**Indexes:**
- `idx_position_override_active_unique` (UNIQUE) on (agreement_code, ok_version, position_code) WHERE status = 'ACTIVE'

## position_override_config_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| override_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT position_override_config_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'ACTIVATED', 'DEACTIVATED'))
- CONSTRAINT position_override_config_audit_pkey PRIMARY KEY (audit_id)

## position_override_config_versions

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| version_id | BIGSERIAL | No | PK |  |
| override_id | UUID | No | FK→position_override_configs |  |
| applies_from | DATE | No |  |  |
| state | TEXT | No |  |  |
| weekly_norm_hours | DECIMAL | Yes |  |  |
| recorded_at | TIMESTAMPTZ | No |  | clock_timestamp() |
| recorded_by | TEXT | No |  |  |

**Constraints:**
- CONSTRAINT position_override_config_versions_state_check CHECK (state IN ('ACTIVE', 'INACTIVE'))
- CONSTRAINT position_override_config_versions_pkey PRIMARY KEY (version_id)
- CONSTRAINT position_override_config_versions_override_id_fkey FOREIGN KEY (override_id) REFERENCES position_override_configs(override_id)

**Indexes:**
- `idx_position_override_config_versions_read` on (override_id, applies_from, recorded_at)

## wage_type_mapping_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| time_type | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| position | TEXT | No |  | '' |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT wage_type_mapping_audit_pkey PRIMARY KEY (audit_id)
- CONSTRAINT wage_type_mapping_audit_action_check_v2 CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED'))

## entitlement_configs

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| config_id | UUID | No | PK | gen_random_uuid() |
| entitlement_type | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| annual_quota | DECIMAL | No |  |  |
| accrual_model | TEXT | No |  | 'IMMEDIATE' |
| reset_month | INT | No |  | 1 |
| carryover_max | DECIMAL | No |  | 0 |
| pro_rate_by_part_time | BOOLEAN | No |  | true |
| is_per_episode | BOOLEAN | No |  | false |
| min_age | INT | Yes |  |  |
| description | TEXT | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| effective_from | DATE | No |  | '0001-01-01' |
| effective_to | DATE | Yes |  |  |
| full_day_only | BOOLEAN | No |  | FALSE |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT entitlement_configs_pkey PRIMARY KEY (config_id)
- CONSTRAINT entitlement_configs_full_day_only_types CHECK (entitlement_type NOT IN ('CARE_DAY', 'SENIOR_DAY') OR full_day_only)
- CONSTRAINT entitlement_configs_vacation_reset_month CHECK (entitlement_type <> 'VACATION' OR reset_month = 9)
- CONSTRAINT entitlement_configs_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT entitlement_configs_no_overlap EXCLUDE USING gist (entitlement_type WITH =, agreement_code WITH =, ok_version WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_ec_natural_key_open` (UNIQUE) on (entitlement_type, agreement_code, ok_version) WHERE effective_to IS NULL
- `idx_ec_natural_key_history` (UNIQUE) on (entitlement_type, agreement_code, ok_version, effective_from)

## entitlement_config_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| config_id | UUID | No |  |  |
| entitlement_type | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT entitlement_config_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED'))
- CONSTRAINT entitlement_config_audit_pkey PRIMARY KEY (audit_id)

## entitlement_balances

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| balance_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No |  |  |
| entitlement_type | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| total_quota | DECIMAL | No |  |  |
| used | DECIMAL | No |  | 0 |
| planned | DECIMAL | No |  | 0 |
| carryover_in | DECIMAL | No |  | 0 |
| pending_used_delta | DECIMAL | No |  | 0 |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT entitlement_balances_pkey PRIMARY KEY (balance_id)
- CONSTRAINT entitlement_balances_employee_id_entitlement_type_entitleme_key UNIQUE (employee_id, entitlement_type, entitlement_year)

## time_entries_projection

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| event_id | UUID | No | PK |  |
| employee_id | TEXT | No |  |  |
| date | DATE | No |  |  |
| hours | NUMERIC(8,4) | No |  |  |
| start_time | TIME | Yes |  |  |
| end_time | TIME | Yes |  |  |
| task_id | TEXT | Yes |  |  |
| activity_type | TEXT | Yes |  |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| voluntary_unsocial_hours | BOOLEAN | No |  | false |
| occurred_at | TIMESTAMPTZ | No |  |  |
| actor_id | TEXT | Yes |  |  |
| actor_role | TEXT | Yes |  |  |
| correlation_id | UUID | Yes |  |  |
| outbox_id | BIGINT | No |  |  |
| source | TEXT | No |  | 'TIME_POST' |
| superseded_by_outbox_id | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT time_entries_projection_pkey PRIMARY KEY (event_id)
- CONSTRAINT time_entries_projection_source_check CHECK (source IN ('SKEMA', 'TIME_POST'))

**Indexes:**
- `idx_time_entries_proj_emp_date_outbox` on (employee_id, date, outbox_id)
- `idx_time_entries_proj_emp_outbox` on (employee_id, outbox_id)
- `ux_time_entries_proj_current_skema_cell` (UNIQUE) on (employee_id, date, task_id) NULLS NOT DISTINCT WHERE source = 'SKEMA' AND superseded_by_outbox_id IS NULL

## absences_projection

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| event_id | UUID | No | PK |  |
| employee_id | TEXT | No |  |  |
| date | DATE | No |  |  |
| absence_type | TEXT | No |  |  |
| hours | NUMERIC(8,4) | No |  |  |
| feriedage | NUMERIC(8,4) | Yes |  |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| occurred_at | TIMESTAMPTZ | No |  |  |
| actor_id | TEXT | Yes |  |  |
| actor_role | TEXT | Yes |  |  |
| correlation_id | UUID | Yes |  |  |
| outbox_id | BIGINT | No |  |  |
| source | TEXT | No |  | 'TIME_POST' |
| superseded_by_outbox_id | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT absences_projection_pkey PRIMARY KEY (event_id)
- CONSTRAINT absences_projection_source_check CHECK (source IN ('SKEMA', 'TIME_POST'))

**Indexes:**
- `idx_absences_proj_emp_date_outbox` on (employee_id, date, outbox_id)
- `idx_absences_proj_emp_outbox` on (employee_id, outbox_id)
- `ux_absences_proj_current_skema_cell` (UNIQUE) on (employee_id, date, absence_type) WHERE source = 'SKEMA' AND superseded_by_outbox_id IS NULL

## work_time_projection

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No |  |  |
| date | DATE | No |  |  |
| intervals | JSONB | No |  | '[]'::jsonb |
| occurred_at | TIMESTAMPTZ | No |  |  |
| actor_id | TEXT | Yes |  |  |
| actor_role | TEXT | Yes |  |  |
| correlation_id | UUID | Yes |  |  |
| outbox_id | BIGINT | No |  |  |
| cleared_by_outbox_id | BIGINT | Yes |  |  |

**Constraints:**
- CONSTRAINT work_time_projection_pkey PRIMARY KEY (employee_id, date)

## overtime_balances

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| balance_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| period_year | INT | No |  |  |
| accumulated | DECIMAL | No |  | 0 |
| paid_out | DECIMAL | No |  | 0 |
| afspadsering_used | DECIMAL | No |  | 0 |
| compensation_model | TEXT | No |  | 'AFSPADSERING' |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT overtime_balances_pkey PRIMARY KEY (balance_id)
- CONSTRAINT overtime_balances_employee_id_period_year_key UNIQUE (employee_id, period_year)
- CONSTRAINT overtime_balances_compensation_model_check CHECK (compensation_model IN ('AFSPADSERING', 'UDBETALING'))

**Indexes:**
- `idx_overtime_balances_employee` on (employee_id)

## overtime_pre_approvals

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No |  |  |
| period_start | DATE | No |  |  |
| period_end | DATE | No |  |  |
| max_hours | DECIMAL | No |  |  |
| approved_by | TEXT | Yes |  |  |
| approved_at | TIMESTAMPTZ | Yes |  |  |
| status | TEXT | No |  | 'PENDING' |
| reason | TEXT | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| authorization_mode | TEXT | No |  | 'PRIOR_APPROVAL' |
| necessity_reason | TEXT | Yes |  |  |
| acknowledged_at | TIMESTAMPTZ | Yes |  |  |
| acknowledged_by | TEXT | Yes |  |  |

**Constraints:**
- CONSTRAINT overtime_pre_approvals_status_check CHECK (status IN ('PENDING', 'APPROVED', 'REJECTED'))
- CONSTRAINT overtime_pre_approvals_pkey PRIMARY KEY (id)
- CONSTRAINT overtime_pre_approvals_authorization_mode_check CHECK (authorization_mode IN ('PRIOR_APPROVAL', 'POST_HOC_NECESSITY'))

**Indexes:**
- `idx_overtime_pre_approvals_employee` on (employee_id)
- `idx_overtime_pre_approvals_status` on (status)

## segment_manifests

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| manifest_id | UUID | No | PK |  |
| period_start | DATE | No |  |  |
| period_end | DATE | No |  |  |
| employee_id | TEXT | No |  |  |
| calculation_kind | TEXT | No |  |  |
| boundary_cause_summary | TEXT[] | No |  |  |
| created_at | TIMESTAMPTZ | No |  | now() |
| segments_jsonb | JSONB | No |  |  |
| plan_inputs_jsonb | JSONB | Yes |  |  |

**Constraints:**
- CONSTRAINT segment_manifests_pkey PRIMARY KEY (manifest_id)

**Indexes:**
- `idx_segment_manifests_employee_period` on (employee_id, period_start)
- `idx_segment_manifests_boundary_cause` on (boundary_cause_summary)

## role_config_overrides

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| override_id | UUID | No | PK | gen_random_uuid() |
| employment_category | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| ok_version | TEXT | No |  |  |
| effective_from | DATE | No |  | '0001-01-01' |
| effective_to | DATE | Yes |  |  |
| version | BIGINT | No |  | 1 |
| merarbejde_compensation_right | TEXT | Yes |  |  |
| has_merarbejde | BOOLEAN | Yes |  |  |
| has_overtime | BOOLEAN | Yes |  |  |
| has_evening_supplement | BOOLEAN | Yes |  |  |
| has_night_supplement | BOOLEAN | Yes |  |  |
| has_weekend_supplement | BOOLEAN | Yes |  |  |
| has_holiday_supplement | BOOLEAN | Yes |  |  |
| weekly_norm_hours | NUMERIC(5,2) | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| created_by | TEXT | No |  |  |
| created_by_role | TEXT | No |  |  |

**Constraints:**
- CONSTRAINT role_config_overrides_merarbejde_compensation_right_check CHECK (merarbejde_compensation_right IN ('CONTRACTUAL', 'DISCRETIONARY', 'NONE'))
- CONSTRAINT role_config_overrides_pkey PRIMARY KEY (override_id)
- CONSTRAINT role_config_overrides_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT role_config_overrides_no_overlap EXCLUDE USING gist (employment_category WITH =, agreement_code WITH =, ok_version WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_role_config_overrides_live` (UNIQUE) on (employment_category, agreement_code, ok_version) WHERE effective_to IS NULL
- `idx_role_config_overrides_history` (UNIQUE) on (employment_category, agreement_code, ok_version, effective_from)

## role_config_override_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| override_id | UUID | No | FK→role_config_overrides |  |
| action | TEXT | No |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT role_config_override_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'SUPERSEDED', 'SOFT_DELETED'))
- CONSTRAINT role_config_override_audit_pkey PRIMARY KEY (audit_id)
- CONSTRAINT role_config_override_audit_override_id_fkey FOREIGN KEY (override_id) REFERENCES role_config_overrides(override_id)

**Indexes:**
- `idx_role_config_override_audit_override` on (override_id)

## overtime_authorization_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| pre_approval_id | UUID | No | FK→overtime_pre_approvals |  |
| action | TEXT | No |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT overtime_authorization_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'NECESSITY_ACKNOWLEDGED'))
- CONSTRAINT overtime_authorization_audit_pkey PRIMARY KEY (audit_id)
- CONSTRAINT overtime_authorization_audit_pre_approval_id_fkey FOREIGN KEY (pre_approval_id) REFERENCES overtime_pre_approvals(id)

**Indexes:**
- `idx_overtime_authorization_audit_pre_approval` on (pre_approval_id)

## audit_projection

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| projection_id | UUID | No | PK | gen_random_uuid() |
| event_id | UUID | No | UNIQUE |  |
| outbox_id | BIGINT | No |  |  |
| event_type | TEXT | No |  |  |
| visibility_scope | TEXT | No |  |  |
| target_org_id | TEXT | Yes | FK→organizations |  |
| target_resource_id | TEXT | Yes |  |  |
| actor_id | TEXT | Yes |  |  |
| actor_primary_org_id | TEXT | Yes |  |  |
| occurred_at | TIMESTAMPTZ | No |  |  |
| correlation_id | UUID | Yes |  |  |
| details | JSONB | No |  |  |
| projected_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT audit_projection_visibility_scope_check CHECK (visibility_scope IN ('TENANT_TARGETED', 'GLOBAL_TENANT_VISIBLE', 'GLOBAL_ADMIN_ONLY'))
- CONSTRAINT chk_target_org_required_when_tenant CHECK ( (visibility_scope = 'TENANT_TARGETED' AND target_org_id IS NOT NULL) OR (visibility_scope IN ('GLOBAL_TENANT_VISIBLE', 'GLOBAL_ADMIN_ONLY')) )
- CONSTRAINT audit_projection_pkey PRIMARY KEY (projection_id)
- CONSTRAINT audit_projection_event_id_key UNIQUE (event_id)
- CONSTRAINT audit_projection_target_org_id_fkey FOREIGN KEY (target_org_id) REFERENCES organizations(org_id)

**Indexes:**
- `idx_audit_projection_target_org_time` on (target_org_id, occurred_at DESC) WHERE target_org_id IS NOT NULL
- `idx_audit_projection_global_visible` on (occurred_at DESC) WHERE visibility_scope = 'GLOBAL_TENANT_VISIBLE'
- `idx_audit_projection_actor_org_time` on (actor_primary_org_id, occurred_at DESC) WHERE actor_primary_org_id IS NOT NULL
- `idx_audit_projection_event_type_time` on (event_type, occurred_at DESC)
- `idx_audit_projection_outbox_id` on (outbox_id)

## reporting_lines

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| reporting_line_id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No | FK→users |  |
| manager_id | TEXT | No | FK→users |  |
| organisation_id | TEXT | No | FK→organizations |  |
| relationship | TEXT | No |  | 'PRIMARY' |
| effective_from | DATE | No |  |  |
| effective_to | DATE | Yes |  |  |
| source | TEXT | No |  | 'MANUAL' |
| version | BIGINT | No |  | 1 |
| created_by | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| scheduled_expiry | DATE | Yes |  |  |

**Constraints:**
- CONSTRAINT reporting_lines_relationship_check CHECK (relationship IN ('PRIMARY', 'ACTING'))
- CONSTRAINT reporting_lines_check CHECK (employee_id <> manager_id)
- CONSTRAINT reporting_lines_pkey PRIMARY KEY (reporting_line_id)
- CONSTRAINT reporting_lines_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT reporting_lines_manager_id_fkey FOREIGN KEY (manager_id) REFERENCES users(user_id)
- CONSTRAINT reporting_lines_organisation_id_fkey FOREIGN KEY (organisation_id) REFERENCES organizations(org_id)
- CONSTRAINT reporting_lines_source_check CHECK (source IN ('MANUAL', 'HR_IMPORT', 'SELF_DELEGATION'))
- CONSTRAINT reporting_lines_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT reporting_lines_no_overlap EXCLUDE USING gist (employee_id WITH =, relationship WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `uq_reporting_line_active_primary` (UNIQUE) on (employee_id) WHERE effective_to IS NULL AND relationship = 'PRIMARY'
- `uq_reporting_line_active_acting` (UNIQUE) on (employee_id) WHERE effective_to IS NULL AND relationship = 'ACTING'
- `idx_reporting_lines_manager` on (manager_id) WHERE effective_to IS NULL
- `idx_reporting_lines_employee_history` on (employee_id, effective_from DESC)
- `idx_reporting_lines_tree_root` on (organisation_id) WHERE effective_to IS NULL

## reporting_line_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| reporting_line_id | UUID | No |  |  |
| action | TEXT | No |  |  |
| actor_id | TEXT | No |  |  |
| correlation_id | UUID | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| metadata | JSONB | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT reporting_line_audit_action_check CHECK (action IN ( 'ASSIGNED', 'SUPERSEDED', 'ACTING_ASSIGNED', 'ACTING_ENDED', 'BULK_IMPORTED', 'MANAGER_DEACTIVATED' ))
- CONSTRAINT reporting_line_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_reporting_line_audit_line` on (reporting_line_id)

## employee_entitlement_eligibility

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| id | UUID | No | PK | gen_random_uuid() |
| employee_id | TEXT | No | FK→users |  |
| entitlement_type | TEXT | No |  |  |
| eligible | BOOLEAN | No |  |  |
| effective_from | DATE | No |  | '0001-01-01' |
| effective_to | DATE | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT employee_entitlement_eligibility_pkey PRIMARY KEY (id)
- CONSTRAINT employee_entitlement_eligibility_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT employee_entitlement_eligibility_end_not_before_start CHECK (effective_to IS NULL OR effective_to >= effective_from)
- CONSTRAINT employee_entitlement_eligibility_no_overlap EXCLUDE USING gist (employee_id WITH =, entitlement_type WITH =, daterange(effective_from, effective_to, '[)') WITH &&)

**Indexes:**
- `idx_employee_entitlement_eligibility_live` (UNIQUE) on (employee_id, entitlement_type) WHERE effective_to IS NULL
- `idx_employee_entitlement_eligibility_history` (UNIQUE) on (employee_id, entitlement_type, effective_from)

## employee_entitlement_eligibility_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| eligibility_id | UUID | No |  |  |
| employee_id | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| timestamp | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT employee_entitlement_eligibility_audit_action_check CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED'))
- CONSTRAINT employee_entitlement_eligibility_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_employee_entitlement_eligibility_audit_eligibility_id` on (eligibility_id)
- `idx_employee_entitlement_eligibility_audit_employee_id` on (employee_id)

## vacation_settlements

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No | FK→users |  |
| entitlement_type | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| sequence | INT | No |  |  |
| settlement_state | TEXT | No |  |  |
| trigger | TEXT | No |  |  |
| snapshot | JSONB | No |  |  |
| transfer_days | NUMERIC(6,2) | No |  | 0 |
| payout_days | NUMERIC(6,2) | No |  | 0 |
| forfeit_days | NUMERIC(6,2) | No |  | 0 |
| feriehindring_transfer_days | NUMERIC(6,2) | No |  | 0 |
| feriehindring_reason | TEXT | Yes |  |  |
| payout_reconciled_at | TIMESTAMPTZ | Yes |  |  |
| payout_reconciled_by | TEXT | Yes |  |  |
| review_disposition | TEXT | Yes |  |  |
| claim_disposition_days | NUMERIC(6,2) | Yes |  |  |
| bare_reversal_not_due | BOOLEAN | No |  | FALSE |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT vacation_settlements_settlement_state_check CHECK (settlement_state IN ('PENDING_REVIEW', 'SETTLED', 'REVERSED'))
- CONSTRAINT vacation_settlements_trigger_check CHECK (trigger IN ('YEAR_END', 'TERMINATION'))
- CONSTRAINT vacation_settlements_payout_reconciled_paired CHECK ( (payout_reconciled_at IS NULL AND payout_reconciled_by IS NULL) OR (payout_reconciled_at IS NOT NULL AND payout_reconciled_by IS NOT NULL) )
- CONSTRAINT vacation_settlements_positive_counters CHECK (sequence >= 1 AND version >= 1)
- CONSTRAINT vacation_settlements_pkey PRIMARY KEY (employee_id, entitlement_type, entitlement_year, sequence)
- CONSTRAINT vacation_settlements_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT vacation_settlements_bare_reversal_reversed_only CHECK (bare_reversal_not_due = FALSE OR settlement_state = 'REVERSED')
- CONSTRAINT vacation_settlements_claim_disposition_nonneg CHECK (claim_disposition_days IS NULL OR claim_disposition_days >= 0)
- CONSTRAINT vacation_settlements_claim_disposition_paired CHECK ( (claim_disposition_days IS NOT NULL) = (review_disposition IS NOT NULL AND review_disposition IN ('MODREGNING', 'WAIVED')) )
- CONSTRAINT vacation_settlements_review_disposition CHECK ( review_disposition IS NULL OR review_disposition IN ('FORFEIT', 'DEFER', 'MODREGNING', 'WAIVED', 'FERIEHINDRING') )
- CONSTRAINT vacation_settlements_disposition_state CHECK ( review_disposition IS NULL OR (review_disposition = 'DEFER' AND settlement_state IN ('PENDING_REVIEW', 'REVERSED')) OR (review_disposition IN ('FORFEIT', 'MODREGNING', 'WAIVED', 'FERIEHINDRING') AND settlement_state <> 'PENDING_REVIEW') )
- CONSTRAINT vacation_settlements_nonneg_buckets CHECK ( transfer_days >= 0 AND payout_days >= 0 AND forfeit_days >= 0 AND feriehindring_transfer_days >= 0 )
- CONSTRAINT vacation_settlements_feriehindring_paired CHECK ( (feriehindring_reason IS NOT NULL) = (review_disposition IS NOT NULL AND review_disposition = 'FERIEHINDRING') AND ( feriehindring_transfer_days = 0 OR (review_disposition IS NOT NULL AND review_disposition = 'FERIEHINDRING') ) )

**Indexes:**
- `idx_vacation_settlements_active` (UNIQUE) on (employee_id, entitlement_type, entitlement_year) WHERE settlement_state <> 'REVERSED'
- `idx_vacation_settlements_employee` on (employee_id)
- `idx_vacation_settlements_bare_reversal_marker` (UNIQUE) on (employee_id, entitlement_type, entitlement_year) WHERE bare_reversal_not_due

## vacation_transfer_agreements

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No | FK→users |  |
| entitlement_year | INT | No |  |  |
| entitlement_type | TEXT | No |  |  |
| transfer_days | NUMERIC(6,2) | No |  |  |
| agreement_date | DATE | No |  |  |
| recorded_by | TEXT | No |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT vacation_transfer_agreements_transfer_days_check CHECK (transfer_days >= 0)
- CONSTRAINT vacation_transfer_agreements_pkey PRIMARY KEY (employee_id, entitlement_year, entitlement_type)
- CONSTRAINT vacation_transfer_agreements_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)

**Indexes:**
- `idx_vacation_transfer_agreements_employee` on (employee_id)

## vacation_settlement_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| employee_id | TEXT | No |  |  |
| entitlement_type | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| sequence | INT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| audit_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT vacation_settlement_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED'))
- CONSTRAINT vacation_settlement_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_vacation_settlement_audit_employee` on (employee_id)
- `idx_vacation_settlement_audit_at` on (audit_at)

## vacation_debt_decisions

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No | FK→users |  |
| entitlement_year | INT | No |  |  |
| cause | TEXT | No |  |  |
| outcome | TEXT | No |  |  |
| reason | TEXT | No |  |  |
| earned | NUMERIC | No |  |  |
| brought_in | NUMERIC | No |  |  |
| taken | NUMERIC | No |  |  |
| version | BIGINT | No |  | 1 |
| decided_by | TEXT | No |  |  |
| decided_at | TIMESTAMPTZ | No |  |  |

**Constraints:**
- CONSTRAINT vacation_debt_decisions_cause_check CHECK (cause IN ('AGREED_ADVANCE', 'ERROR_OR_CORRECTION'))
- CONSTRAINT vacation_debt_decisions_outcome_check CHECK (outcome IN ('CLAIMED', 'GIVEN_UP', 'WITHDRAWN'))
- CONSTRAINT vacation_debt_decisions_reason_check CHECK (btrim(reason) <> '')
- CONSTRAINT vacation_debt_decisions_pkey PRIMARY KEY (employee_id, entitlement_year)
- CONSTRAINT vacation_debt_decisions_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)

## vacation_debt_decision_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| employee_id | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | No |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | No |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| audit_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT vacation_debt_decision_audit_action_check CHECK (action IN ('CREATED', 'UPDATED'))
- CONSTRAINT vacation_debt_decision_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_vacation_debt_decision_audit_employee` on (employee_id)
- `idx_vacation_debt_decision_audit_at` on (audit_at)

## vacation_transfer_agreement_audit

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| audit_id | BIGSERIAL | No | PK |  |
| employee_id | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| entitlement_type | TEXT | No |  |  |
| action | TEXT | No |  |  |
| previous_data | JSONB | Yes |  |  |
| new_data | JSONB | Yes |  |  |
| version_before | BIGINT | Yes |  |  |
| version_after | BIGINT | Yes |  |  |
| actor_id | TEXT | No |  |  |
| actor_role | TEXT | No |  |  |
| audit_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT vacation_transfer_agreement_audit_action_check CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED'))
- CONSTRAINT vacation_transfer_agreement_audit_pkey PRIMARY KEY (audit_id)

**Indexes:**
- `idx_vacation_transfer_agreement_audit_employee` on (employee_id)
- `idx_vacation_transfer_agreement_audit_at` on (audit_at)

## settlement_payroll_inbox

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| source_event_id | UUID | No |  |  |
| employee_id | TEXT | Yes | FK→users |  |
| entitlement_type | TEXT | Yes |  |  |
| entitlement_year | INT | Yes |  |  |
| sequence | INT | Yes |  |  |
| bucket | TEXT | No |  |  |
| processing_status | TEXT | No |  |  |
| attempts | INT | No |  | 0 |
| last_error | TEXT | Yes |  |  |
| next_attempt_at | TIMESTAMPTZ | Yes |  |  |
| missing_pay_code | TEXT | Yes |  |  |
| processed_at | TIMESTAMPTZ | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT settlement_payroll_inbox_attempts_check CHECK (attempts >= 0)
- CONSTRAINT settlement_payroll_inbox_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT settlement_payroll_inbox_pkey PRIMARY KEY (source_event_id, bucket)
- CONSTRAINT settlement_payroll_inbox_processing_status CHECK (processing_status IN ('RETRY_PENDING', 'PROCESSED', 'SKIPPED_RECONCILED', 'SKIPPED_VOIDED', 'DEAD_LETTER'))

**Indexes:**
- `idx_settlement_payroll_inbox_retry_pending` on (processing_status) WHERE processing_status = 'RETRY_PENDING'
- `idx_settlement_payroll_inbox_settlement` on (employee_id, entitlement_type, entitlement_year, sequence, bucket)
- `idx_settlement_payroll_inbox_open` on (created_at) WHERE bucket = '_EVENT' AND processing_status IN ('DEAD_LETTER', 'RETRY_PENDING')

## settlement_export_lines

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| line_id | BIGSERIAL | No | PK |  |
| employee_id | TEXT | No | FK→users |  |
| entitlement_type | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| sequence | INT | No |  |  |
| bucket | TEXT | No |  |  |
| wage_type | TEXT | No |  |  |
| hours | NUMERIC(8,2) | No |  |  |
| amount | NUMERIC(12,2) | No |  | 0 |
| ok_version | TEXT | No |  |  |
| agreement_code | TEXT | No |  |  |
| position | TEXT | No |  | '' |
| period_start | DATE | No |  |  |
| period_end | DATE | No |  |  |
| source_event_id | UUID | No |  |  |
| line_kind | TEXT | No |  | 'ORIGINAL' |
| reverses_line_id | BIGINT | Yes |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| created_by | TEXT | No |  |  |

**Constraints:**
- CONSTRAINT settlement_export_lines_hours_check CHECK (hours >= 0)
- CONSTRAINT settlement_export_lines_amount_check CHECK (amount = 0)
- CONSTRAINT settlement_export_lines_pkey PRIMARY KEY (line_id)
- CONSTRAINT settlement_export_lines_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT settlement_export_lines_line_kind CHECK (line_kind IN ('ORIGINAL', 'REVERSAL'))
- CONSTRAINT settlement_export_lines_reverses_line_fk FOREIGN KEY (reverses_line_id) REFERENCES settlement_export_lines (line_id)
- CONSTRAINT settlement_export_lines_reversal_pairing CHECK ((reverses_line_id IS NOT NULL) = (line_kind = 'REVERSAL'))

**Indexes:**
- `idx_settlement_export_lines_bucket` (UNIQUE) on (employee_id, entitlement_type, entitlement_year, sequence, bucket)
- `idx_settlement_export_lines_employee` on (employee_id)

## termination_payout_requests

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| request_id | BIGSERIAL | No | PK |  |
| employee_id | TEXT | No | FK→users |  |
| entitlement_type | TEXT | No |  |  |
| entitlement_year | INT | No |  |  |
| settlement_sequence | INT | No |  |  |
| state | TEXT | No |  |  |
| request_date | DATE | No |  |  |
| recorded_by | TEXT | No |  |  |
| evidence_note | TEXT | Yes |  |  |
| version | BIGINT | No |  | 1 |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| updated_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT termination_payout_requests_state CHECK ( state IN ('OPEN', 'LINE_STAGED', 'VOIDED_BY_REVERSAL') )
- CONSTRAINT termination_payout_requests_positive_version CHECK (version >= 1)
- CONSTRAINT termination_payout_requests_pkey PRIMARY KEY (request_id)
- CONSTRAINT termination_payout_requests_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT termination_payout_requests_settlement_fk FOREIGN KEY (employee_id, entitlement_type, entitlement_year, settlement_sequence) REFERENCES vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence)

**Indexes:**
- `idx_termination_payout_requests_nonvoided` (UNIQUE) on (employee_id, entitlement_type, entitlement_year, settlement_sequence) WHERE state <> 'VOIDED_BY_REVERSAL'
- `idx_termination_payout_requests_employee` on (employee_id)

## user_skema_preferences

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No | PK, FK→users |  |
| initialized_at | TIMESTAMPTZ | No |  | NOW() |

**Constraints:**
- CONSTRAINT user_skema_preferences_pkey PRIMARY KEY (employee_id)
- CONSTRAINT user_skema_preferences_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)

## user_absence_selections

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| employee_id | TEXT | No | FK→users |  |
| absence_type | TEXT | No |  |  |
| sort_order | INT | No |  | 0 |

**Constraints:**
- CONSTRAINT user_absence_selections_pkey PRIMARY KEY (employee_id, absence_type)
- CONSTRAINT user_absence_selections_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)

## manager_vikar

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| vikar_id | UUID | No | PK | gen_random_uuid() |
| absent_approver_id | TEXT | No | FK→users |  |
| vikar_user_id | TEXT | No | FK→users |  |
| until_date | DATE | No |  |  |
| reason | TEXT | No |  |  |
| organisation_id | TEXT | No | FK→organizations |  |
| version | BIGINT | No |  | 1 |
| created_by | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| effective_to | DATE | Yes |  |  |

**Constraints:**
- CONSTRAINT manager_vikar_reason_check CHECK (reason IN ('FERIE','SYGDOM','ORLOV','TJENESTEREJSE','ANDET'))
- CONSTRAINT manager_vikar_check CHECK (absent_approver_id <> vikar_user_id)
- CONSTRAINT manager_vikar_pkey PRIMARY KEY (vikar_id)
- CONSTRAINT manager_vikar_absent_approver_id_fkey FOREIGN KEY (absent_approver_id) REFERENCES users(user_id)
- CONSTRAINT manager_vikar_vikar_user_id_fkey FOREIGN KEY (vikar_user_id) REFERENCES users(user_id)
- CONSTRAINT manager_vikar_organisation_id_fkey FOREIGN KEY (organisation_id) REFERENCES organizations(org_id)

**Indexes:**
- `uq_manager_vikar_active` (UNIQUE) on (absent_approver_id) WHERE effective_to IS NULL
- `idx_manager_vikar_vikar` on (vikar_user_id) WHERE effective_to IS NULL

## payroll_export_records

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| export_id | UUID | No | PK |  |
| period_id | UUID | Yes |  |  |
| employee_id | TEXT | No |  |  |
| year | INT | No |  |  |
| month | INT | No |  |  |
| exported_at | TIMESTAMPTZ | No |  | NOW() |
| original_lines | JSONB | No |  |  |
| current_effective_lines | JSONB | No |  |  |
| content_hash | TEXT | No |  |  |
| source | TEXT | No |  | 'CALCULATE_AND_EXPORT' |
| opening_balance | NUMERIC | Yes |  |  |
| closing_balance | NUMERIC | Yes |  |  |
| balance_provenance | TEXT | Yes |  |  |
| flex_cap_state | TEXT | Yes |  |  |
| flex_cap_removed_hours | NUMERIC | Yes |  |  |
| flex_exit_kind | TEXT | Yes |  |  |
| flex_exit_date | DATE | Yes |  |  |
| flex_exit_forfeited_hours | NUMERIC | Yes |  |  |
| flex_exit_deficit_hours | NUMERIC | Yes |  |  |
| flex_minus_cap_breach_hours | NUMERIC | Yes |  |  |
| flex_daily_cap_excess_hours | NUMERIC | Yes |  |  |
| flex_membership_stretches | TEXT | Yes |  |  |

**Constraints:**
- CONSTRAINT payroll_export_records_flex_cap_removed_hours_check CHECK (flex_cap_removed_hours >= 0)
- CONSTRAINT payroll_export_records_flex_exit_forfeited_hours_check CHECK (flex_exit_forfeited_hours >= 0)
- CONSTRAINT payroll_export_records_flex_exit_deficit_hours_check CHECK (flex_exit_deficit_hours >= 0)
- CONSTRAINT payroll_export_records_flex_minus_cap_breach_hours_check CHECK (flex_minus_cap_breach_hours >= 0)
- CONSTRAINT payroll_export_records_flex_daily_cap_excess_hours_check CHECK (flex_daily_cap_excess_hours >= 0)
- CONSTRAINT payroll_export_records_pkey PRIMARY KEY (export_id)
- CONSTRAINT uq_payroll_export_employee_month UNIQUE (employee_id, year, month)
- CONSTRAINT payroll_export_records_balances_paired CHECK ( (opening_balance IS NULL AND closing_balance IS NULL AND balance_provenance IS NULL AND flex_cap_state IS NULL AND flex_cap_removed_hours IS NULL AND flex_exit_kind IS NULL AND flex_exit_date IS NULL AND flex_exit_forfeited_hours IS NULL AND flex_exit_deficit_hours IS NULL AND flex_minus_cap_breach_hours IS NULL AND flex_daily_cap_excess_hours IS NULL AND flex_membership_stretches IS NULL) OR (opening_balance IS NOT NULL AND closing_balance IS NOT NULL AND balance_provenance IS NOT NULL AND balance_provenance IN ('LEDGER_START', 'CHAINED', 'REHIRE') AND flex_cap_state IS NOT NULL AND flex_cap_state IN ('NO_CAP_CONFIGURED', 'WITHIN_CAP', 'FORFEITED', 'PAID_1_1', 'EXCEPTION', 'OFF_SCHEME') AND flex_cap_removed_hours IS NOT NULL AND flex_daily_cap_excess_hours IS NOT NULL AND (flex_cap_state NOT IN ('FORFEITED', 'PAID_1_1') OR flex_cap_removed_hours > 0) AND flex_membership_stretches IS NOT NULL AND flex_membership_stretches ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON\|OFF)(; [0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON\|OFF))*$' AND num_nonnulls(flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours) IN (0, 4) AND (flex_exit_kind IS NULL OR flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME')) AND (flex_exit_date IS NULL OR flex_exit_date BETWEEN make_date(year, month, 1) AND ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)) AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0) AND (flex_exit_kind IS DISTINCT FROM 'LEFT_SCHEME' OR flex_exit_date <> ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1) OR closing_balance = 0) AND (flex_cap_state <> 'OFF_SCHEME' OR (opening_balance = 0 AND closing_balance = 0 AND flex_cap_removed_hours = 0 AND flex_daily_cap_excess_hours = 0 AND flex_exit_kind IS NULL)) AND (flex_minus_cap_breach_hours IS NULL OR (flex_exit_kind IS DISTINCT FROM 'LEAVER' AND flex_exit_date IS DISTINCT FROM ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)))) )

**Indexes:**
- `idx_payroll_export_records_period` on (period_id)

## payroll_deliveries

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| delivery_seq | BIGSERIAL | No | PK |  |
| message_id | UUID | No | UNIQUE |  |
| kind | TEXT | No |  |  |
| employee_id | TEXT | No |  |  |
| year | INT | No |  |  |
| month | INT | No |  |  |
| body | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  |  |
| next_attempt_at | TIMESTAMPTZ | No |  |  |
| attempt_count | INT | No |  | 0 |
| last_attempt_at | TIMESTAMPTZ | Yes |  |  |
| last_status_code | INT | Yes |  |  |
| last_error | TEXT | Yes |  |  |
| delivered_at | TIMESTAMPTZ | Yes |  |  |

**Constraints:**
- CONSTRAINT payroll_deliveries_kind_check CHECK (kind IN ('EXPORT', 'CORRECTION'))
- CONSTRAINT payroll_deliveries_month_check CHECK (month BETWEEN 1 AND 12)
- CONSTRAINT payroll_deliveries_attempt_count_check CHECK (attempt_count >= 0)
- CONSTRAINT payroll_deliveries_pkey PRIMARY KEY (delivery_seq)
- CONSTRAINT payroll_deliveries_message_id_key UNIQUE (message_id)

**Indexes:**
- `idx_payroll_deliveries_pending` on (employee_id, delivery_seq) WHERE delivered_at IS NULL
- `idx_payroll_deliveries_month` on (employee_id, year, month)

## payroll_corrections

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| correction_id | UUID | No | PK |  |
| idempotency_token | UUID | No | UNIQUE |  |
| employee_id | TEXT | No |  |  |
| year | INT | No |  |  |
| month | INT | No |  |  |
| answer | TEXT | No |  |  |
| created_at | TIMESTAMPTZ | No |  |  |

**Constraints:**
- CONSTRAINT payroll_corrections_month_check CHECK (month BETWEEN 1 AND 12)
- CONSTRAINT payroll_corrections_pkey PRIMARY KEY (correction_id)
- CONSTRAINT payroll_corrections_idempotency_token_key UNIQUE (idempotency_token)

## hr_backdate_worklist

| Column | Type | Null | Key | Default |
|--------|------|------|-----|---------|
| worklist_id | UUID | No | PK |  |
| employee_id | TEXT | No | FK→users |  |
| kind | TEXT | No |  |  |
| year | INT | Yes |  |  |
| month | INT | Yes |  |  |
| export_id | UUID | Yes |  |  |
| entitlement_type | TEXT | Yes |  |  |
| entitlement_year | INT | Yes |  |  |
| triggers | JSONB | No |  |  |
| created_at | TIMESTAMPTZ | No |  | NOW() |
| created_by | TEXT | No |  |  |
| resolved_at | TIMESTAMPTZ | Yes |  |  |
| resolved_by | TEXT | Yes |  |  |
| resolution | TEXT | Yes |  |  |
| resolution_reason | TEXT | Yes |  |  |
| version | BIGINT | No |  | 1 |

**Constraints:**
- CONSTRAINT hr_backdate_worklist_kind_check CHECK (kind IN ('EXPORTED_MONTH', 'SETTLED_YEAR'))
- CONSTRAINT hr_backdate_worklist_kind_keys CHECK ( (kind = 'EXPORTED_MONTH' AND year IS NOT NULL AND month IS NOT NULL AND export_id IS NOT NULL AND entitlement_type IS NULL AND entitlement_year IS NULL) OR (kind = 'SETTLED_YEAR' AND entitlement_type IS NOT NULL AND entitlement_year IS NOT NULL AND year IS NULL AND month IS NULL AND export_id IS NULL) )
- CONSTRAINT hr_backdate_worklist_month_range CHECK (month IS NULL OR month BETWEEN 1 AND 12)
- CONSTRAINT hr_backdate_worklist_triggers_array CHECK ( jsonb_typeof(triggers) = 'array' AND jsonb_array_length(triggers) >= 1 )
- CONSTRAINT hr_backdate_worklist_pkey PRIMARY KEY (worklist_id)
- CONSTRAINT hr_backdate_worklist_employee_id_fkey FOREIGN KEY (employee_id) REFERENCES users(user_id)
- CONSTRAINT hr_backdate_worklist_resolution_check CHECK (resolution IN ('RECALCULATED', 'DISMISSED', 'HANDLED_MANUALLY'))
- CONSTRAINT hr_backdate_worklist_resolution_paired CHECK ( (resolved_at IS NULL AND resolved_by IS NULL AND resolution IS NULL) OR (resolved_at IS NOT NULL AND resolved_by IS NOT NULL AND resolution IS NOT NULL) )

**Indexes:**
- `idx_hr_backdate_worklist_open_month` (UNIQUE) on (employee_id, year, month) WHERE resolved_at IS NULL AND kind = 'EXPORTED_MONTH'
- `idx_hr_backdate_worklist_open_year` (UNIQUE) on (employee_id, entitlement_type, entitlement_year) WHERE resolved_at IS NULL AND kind = 'SETTLED_YEAR'
- `idx_hr_backdate_worklist_employee_open` on (employee_id) WHERE resolved_at IS NULL

---

## Table Summary

| # | Table | Audit? |
|---|-------|--------|
| 1 | schema_migrations | -- |
| 2 | event_streams | -- |
| 3 | events | -- |
| 4 | outbox_events | -- |
| 5 | outbox_messages | -- |
| 6 | orchestrator_tasks | -- |
| 7 | rule_versions | -- |
| 8 | wage_type_mappings | -- |
| 9 | audit_log | -- |
| 10 | organizations | -- |
| 11 | units | -- |
| 12 | users | -- |
| 13 | employee_profiles | -- |
| 14 | employee_profile_audit | audit |
| 15 | unit_leaders | -- |
| 16 | user_agreement_codes | -- |
| 17 | user_agreement_codes_audit | audit |
| 18 | user_organisations | -- |
| 19 | user_organisations_audit | audit |
| 20 | users_audit | audit |
| 21 | roles | -- |
| 22 | role_assignments | -- |
| 23 | role_assignment_audit | audit |
| 24 | local_configurations | -- |
| 25 | local_configuration_audit | audit |
| 26 | local_agreement_profiles | -- |
| 27 | local_agreement_profile_audit | audit |
| 28 | customary_days | -- |
| 29 | customary_days_audit | audit |
| 30 | employee_hr_facts | -- |
| 31 | employee_hr_facts_audit | audit |
| 32 | flex_cap_exceptions | -- |
| 33 | approval_periods | -- |
| 34 | approval_audit | audit |
| 35 | projects | -- |
| 36 | user_project_selections | -- |
| 37 | absence_type_visibility | -- |
| 38 | positions | -- |
| 39 | agreement_configs | -- |
| 40 | agreement_config_audit | audit |
| 41 | compensatory_rest | -- |
| 42 | position_override_configs | -- |
| 43 | position_override_config_audit | audit |
| 44 | position_override_config_versions | -- |
| 45 | wage_type_mapping_audit | audit |
| 46 | entitlement_configs | -- |
| 47 | entitlement_config_audit | audit |
| 48 | entitlement_balances | -- |
| 49 | time_entries_projection | -- |
| 50 | absences_projection | -- |
| 51 | work_time_projection | -- |
| 52 | overtime_balances | -- |
| 53 | overtime_pre_approvals | -- |
| 54 | segment_manifests | -- |
| 55 | role_config_overrides | -- |
| 56 | role_config_override_audit | audit |
| 57 | overtime_authorization_audit | audit |
| 58 | audit_projection | -- |
| 59 | reporting_lines | -- |
| 60 | reporting_line_audit | audit |
| 61 | employee_entitlement_eligibility | -- |
| 62 | employee_entitlement_eligibility_audit | audit |
| 63 | vacation_settlements | -- |
| 64 | vacation_transfer_agreements | -- |
| 65 | vacation_settlement_audit | audit |
| 66 | vacation_debt_decisions | -- |
| 67 | vacation_debt_decision_audit | audit |
| 68 | vacation_transfer_agreement_audit | audit |
| 69 | settlement_payroll_inbox | -- |
| 70 | settlement_export_lines | -- |
| 71 | termination_payout_requests | -- |
| 72 | user_skema_preferences | -- |
| 73 | user_absence_selections | -- |
| 74 | manager_vikar | -- |
| 75 | payroll_export_records | -- |
| 76 | payroll_deliveries | -- |
| 77 | payroll_corrections | -- |
| 78 | hr_backdate_worklist | -- |

