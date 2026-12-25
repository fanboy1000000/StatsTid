-- StatsTid Event Store Schema
-- Sprint 2 initialization

-- =========================================================================
-- S22 / ADR-018 — schema_migrations ledger (must precede any DO $$ block
-- that depends on it; cycle-3 review N-3 ordering invariant).
-- =========================================================================
CREATE TABLE IF NOT EXISTS schema_migrations (
    migration_id  TEXT         PRIMARY KEY,
    applied_at    TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    notes         TEXT         NULL
);

-- Event streams table
CREATE TABLE IF NOT EXISTS event_streams (
    stream_id       TEXT        PRIMARY KEY,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Core events table with per-stream versioning
CREATE TABLE IF NOT EXISTS events (
    global_position BIGSERIAL   PRIMARY KEY,
    event_id        UUID        NOT NULL UNIQUE,
    stream_id       TEXT        NOT NULL REFERENCES event_streams(stream_id),
    stream_version  INT         NOT NULL,
    event_type      TEXT        NOT NULL,
    data            JSONB       NOT NULL,
    occurred_at     TIMESTAMPTZ NOT NULL,
    stored_at       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (stream_id, stream_version)
);

CREATE INDEX IF NOT EXISTS idx_events_stream_id ON events(stream_id);
CREATE INDEX IF NOT EXISTS idx_events_event_type ON events(event_type);
CREATE INDEX IF NOT EXISTS idx_events_occurred_at ON events(occurred_at);

-- S126 / F5 — "the latest event of type T on stream S", the shape behind
-- IEventStore.ReadLatestOfTypeAsync. Neither existing index serves it: (stream_id, stream_version)
-- forces a backward scan of the WHOLE stream filtering event_type, and idx_events_event_type is
-- only selective while a type is rare — which FlexBalanceUpdated stops being as soon as employees
-- accumulate flex history.
--
-- MEASURED on a 1,100-event stream whose one FlexBalanceUpdated sits at version 5, with 18,001
-- FlexBalanceUpdated rows across 300 streams (i.e. the type NOT selective, as in production):
--   without this index: Index Scan Backward on (stream_id, stream_version),
--                       Rows Removed by Filter: 1095, Buffers: 782      -- O(stream length)
--   with this index:    Index Cond covers BOTH predicates, no filter,
--                       Buffers: 4                                       -- O(1)
-- The DESC matches the ORDER BY so the first index entry is the answer.
CREATE INDEX IF NOT EXISTS idx_events_stream_type_version
    ON events (stream_id, event_type, stream_version DESC);

-- =========================================================================
-- S22 / ADR-018 — outbox_events: transactional outbox for state-change +
-- event-store atomicity. State-change endpoints INSERT here inside the
-- caller's tx via IEventStore.EnqueueAsync; OutboxPublisher BackgroundService
-- drains rows in service-id-scoped FIFO order to the canonical event store.
-- =========================================================================
CREATE TABLE IF NOT EXISTS outbox_events (
    outbox_id        BIGSERIAL    PRIMARY KEY,
    service_id       TEXT         NOT NULL,
    stream_id        TEXT         NOT NULL,
    event_id         UUID         NOT NULL UNIQUE,
    event_type       TEXT         NOT NULL,
    event_payload    JSONB        NOT NULL,
    correlation_id   TEXT         NULL,
    actor_id         TEXT         NULL,
    actor_role       TEXT         NULL,
    created_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    published_at     TIMESTAMPTZ  NULL,
    stream_version   INT          NULL,
    attempts         INT          NOT NULL DEFAULT 0,
    last_error       TEXT         NULL,
    last_attempt_at  TIMESTAMPTZ  NULL
);

CREATE INDEX IF NOT EXISTS idx_outbox_unpublished
    ON outbox_events (service_id, outbox_id)
    WHERE published_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_outbox_attempts
    ON outbox_events (service_id, attempts, last_attempt_at)
    WHERE published_at IS NULL AND attempts > 0;

CREATE INDEX IF NOT EXISTS idx_outbox_stream
    ON outbox_events (stream_id, outbox_id)
    WHERE published_at IS NULL;

-- Outbox messages for guaranteed delivery pattern
CREATE TABLE IF NOT EXISTS outbox_messages (
    message_id          UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    destination         TEXT        NOT NULL,
    payload             JSONB       NOT NULL,
    status              TEXT        NOT NULL DEFAULT 'pending',
    attempt_count       INT         NOT NULL DEFAULT 0,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    last_attempt_at     TIMESTAMPTZ,
    delivered_at        TIMESTAMPTZ,
    error_message       TEXT,
    idempotency_token   UUID        UNIQUE
);

CREATE INDEX IF NOT EXISTS idx_outbox_status ON outbox_messages(status);
CREATE INDEX IF NOT EXISTS idx_outbox_created_at ON outbox_messages(created_at);
CREATE INDEX IF NOT EXISTS idx_outbox_destination_status ON outbox_messages(destination, status);

-- Orchestrator task audit trail
CREATE TABLE IF NOT EXISTS orchestrator_tasks (
    task_id         UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    task_type       TEXT        NOT NULL,
    status          TEXT        NOT NULL DEFAULT 'pending',
    input_data      JSONB,
    output_data     JSONB,
    assigned_agent  TEXT,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    started_at      TIMESTAMPTZ,
    completed_at    TIMESTAMPTZ,
    error_message   TEXT
);

CREATE INDEX IF NOT EXISTS idx_orch_tasks_status ON orchestrator_tasks(status);

-- Rule versions (versioned per OK agreement + agreement code)
CREATE TABLE IF NOT EXISTS rule_versions (
    rule_id         TEXT        NOT NULL,
    ok_version      TEXT        NOT NULL,
    rule_name       TEXT        NOT NULL,
    agreement_code  TEXT        NOT NULL,
    effective_from  DATE        NOT NULL,
    effective_to    DATE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (rule_id, ok_version, agreement_code)
);

-- Wage type mappings (versioned per OK agreement, optionally position-specific).
-- S29 / ADR-020: surrogate UUID PK + effective-dating columns baked into the
-- schema so greenfield bootstrap is single-pass. The migration block further
-- down in this file remains idempotent on top of this shape (each ALTER is
-- guarded by IF NOT EXISTS / DROP IF EXISTS) and is the path for legacy
-- environments still on the pre-S29 composite-PK schema.
CREATE TABLE IF NOT EXISTS wage_type_mappings (
    mapping_id      UUID        NOT NULL DEFAULT gen_random_uuid(),
    time_type       TEXT        NOT NULL,
    wage_type       TEXT        NOT NULL CHECK (wage_type ~ '\S'), -- never blank: payroll would export it as a code
    ok_version      TEXT        NOT NULL,
    agreement_code  TEXT        NOT NULL,
    position        TEXT        NOT NULL DEFAULT '',
    description     TEXT,
    effective_from  DATE        NOT NULL,
    effective_to    DATE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (mapping_id)
);

-- ADR-020 D2: at most one open row per natural key (S21 D2.1 partial-unique pattern).
CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_open
    ON wage_type_mappings (time_type, ok_version, agreement_code, position)
    WHERE effective_to IS NULL;

-- ADR-020 D3 conflict target: forbids duplicate history rows on (natural_key, effective_from).
CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_history
    ON wage_type_mappings (time_type, ok_version, agreement_code, position, effective_from);

-- ============================================================
-- SEED DATA
-- ============================================================

-- Seed OK24 rule versions (5 rules x 3 agreements)
INSERT INTO rule_versions (rule_id, ok_version, rule_name, agreement_code, effective_from) VALUES
    ('NORM_CHECK_37H', 'OK24', 'Monthly Norm Check', 'AC', '2024-04-01'),
    ('NORM_CHECK_37H', 'OK24', 'Monthly Norm Check', 'HK', '2024-04-01'),
    ('NORM_CHECK_37H', 'OK24', 'Monthly Norm Check', 'PROSA', '2024-04-01'),
    ('SUPPLEMENT_CALC', 'OK24', 'Supplement Calculation', 'AC', '2024-04-01'),
    ('SUPPLEMENT_CALC', 'OK24', 'Supplement Calculation', 'HK', '2024-04-01'),
    ('SUPPLEMENT_CALC', 'OK24', 'Supplement Calculation', 'PROSA', '2024-04-01'),
    ('OVERTIME_CALC', 'OK24', 'Overtime / Merarbejde Calculation', 'AC', '2024-04-01'),
    ('OVERTIME_CALC', 'OK24', 'Overtime / Merarbejde Calculation', 'HK', '2024-04-01'),
    ('OVERTIME_CALC', 'OK24', 'Overtime / Merarbejde Calculation', 'PROSA', '2024-04-01'),
    ('ABSENCE_CALC', 'OK24', 'Absence Calculation', 'AC', '2024-04-01'),
    ('ABSENCE_CALC', 'OK24', 'Absence Calculation', 'HK', '2024-04-01'),
    ('ABSENCE_CALC', 'OK24', 'Absence Calculation', 'PROSA', '2024-04-01'),
    ('ON_CALL_DUTY', 'OK24', 'On-Call Duty Calculation', 'AC', '2024-04-01'),
    ('ON_CALL_DUTY', 'OK24', 'On-Call Duty Calculation', 'HK', '2024-04-01'),
    ('ON_CALL_DUTY', 'OK24', 'On-Call Duty Calculation', 'PROSA', '2024-04-01')
ON CONFLICT DO NOTHING;

-- Seed OK26 rule versions (5 rules x 3 agreements)
INSERT INTO rule_versions (rule_id, ok_version, rule_name, agreement_code, effective_from) VALUES
    ('NORM_CHECK_37H', 'OK26', 'Monthly Norm Check', 'AC', '2026-04-01'),
    ('NORM_CHECK_37H', 'OK26', 'Monthly Norm Check', 'HK', '2026-04-01'),
    ('NORM_CHECK_37H', 'OK26', 'Monthly Norm Check', 'PROSA', '2026-04-01'),
    ('SUPPLEMENT_CALC', 'OK26', 'Supplement Calculation', 'AC', '2026-04-01'),
    ('SUPPLEMENT_CALC', 'OK26', 'Supplement Calculation', 'HK', '2026-04-01'),
    ('SUPPLEMENT_CALC', 'OK26', 'Supplement Calculation', 'PROSA', '2026-04-01'),
    ('OVERTIME_CALC', 'OK26', 'Overtime / Merarbejde Calculation', 'AC', '2026-04-01'),
    ('OVERTIME_CALC', 'OK26', 'Overtime / Merarbejde Calculation', 'HK', '2026-04-01'),
    ('OVERTIME_CALC', 'OK26', 'Overtime / Merarbejde Calculation', 'PROSA', '2026-04-01'),
    ('ABSENCE_CALC', 'OK26', 'Absence Calculation', 'AC', '2026-04-01'),
    ('ABSENCE_CALC', 'OK26', 'Absence Calculation', 'HK', '2026-04-01'),
    ('ABSENCE_CALC', 'OK26', 'Absence Calculation', 'PROSA', '2026-04-01'),
    ('ON_CALL_DUTY', 'OK26', 'On-Call Duty Calculation', 'AC', '2026-04-01'),
    ('ON_CALL_DUTY', 'OK26', 'On-Call Duty Calculation', 'HK', '2026-04-01'),
    ('ON_CALL_DUTY', 'OK26', 'On-Call Duty Calculation', 'PROSA', '2026-04-01')
ON CONFLICT DO NOTHING;

-- Seed OK24 wage type mappings
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    -- Normal hours (all agreements)
    ('NORMAL_HOURS', 'SLS_0110', 'OK24', 'AC', 'Normal working hours', '2020-01-01'),
    ('NORMAL_HOURS', 'SLS_0110', 'OK24', 'HK', 'Normal working hours', '2020-01-01'),
    ('NORMAL_HOURS', 'SLS_0110', 'OK24', 'PROSA', 'Normal working hours', '2020-01-01'),
    -- Overtime (HK/PROSA)
    ('OVERTIME_50', 'SLS_0210', 'OK24', 'HK', 'Overtime at 50% supplement', '2020-01-01'),
    ('OVERTIME_50', 'SLS_0210', 'OK24', 'PROSA', 'Overtime at 50% supplement', '2020-01-01'),
    ('OVERTIME_100', 'SLS_0220', 'OK24', 'HK', 'Overtime at 100% supplement', '2020-01-01'),
    ('OVERTIME_100', 'SLS_0220', 'OK24', 'PROSA', 'Overtime at 100% supplement', '2020-01-01'),
    -- Merarbejde (AC only)
    ('MERARBEJDE', 'SLS_0310', 'OK24', 'AC', 'Extra work (merarbejde)', '2020-01-01'),
    -- Supplements (HK/PROSA)
    ('EVENING_SUPPLEMENT', 'SLS_0410', 'OK24', 'HK', 'Evening supplement 17-23', '2020-01-01'),
    ('EVENING_SUPPLEMENT', 'SLS_0410', 'OK24', 'PROSA', 'Evening supplement 17-23', '2020-01-01'),
    ('NIGHT_SUPPLEMENT', 'SLS_0420', 'OK24', 'HK', 'Night supplement 23-06', '2020-01-01'),
    ('NIGHT_SUPPLEMENT', 'SLS_0420', 'OK24', 'PROSA', 'Night supplement 23-06', '2020-01-01'),
    ('WEEKEND_SUPPLEMENT', 'SLS_0430', 'OK24', 'HK', 'Weekend supplement', '2020-01-01'),
    ('WEEKEND_SUPPLEMENT', 'SLS_0430', 'OK24', 'PROSA', 'Weekend supplement', '2020-01-01'),
    ('HOLIDAY_SUPPLEMENT', 'SLS_0440', 'OK24', 'HK', 'Public holiday supplement', '2020-01-01'),
    ('HOLIDAY_SUPPLEMENT', 'SLS_0440', 'OK24', 'PROSA', 'Public holiday supplement', '2020-01-01'),
    -- Absence types (all agreements)
    ('VACATION', 'SLS_0510', 'OK24', 'AC', 'Vacation', '2020-01-01'),
    ('VACATION', 'SLS_0510', 'OK24', 'HK', 'Vacation', '2020-01-01'),
    ('VACATION', 'SLS_0510', 'OK24', 'PROSA', 'Vacation', '2020-01-01'),
    ('CARE_DAY', 'SLS_0520', 'OK24', 'AC', 'Care day', '2020-01-01'),
    ('CARE_DAY', 'SLS_0520', 'OK24', 'HK', 'Care day', '2020-01-01'),
    ('CARE_DAY', 'SLS_0520', 'OK24', 'PROSA', 'Care day', '2020-01-01'),
    ('CHILD_SICK_DAY', 'SLS_0530', 'OK24', 'AC', 'Childs 1st sick day', '2020-01-01'),
    ('CHILD_SICK_DAY', 'SLS_0530', 'OK24', 'HK', 'Childs 1st sick day', '2020-01-01'),
    ('CHILD_SICK_DAY', 'SLS_0530', 'OK24', 'PROSA', 'Childs 1st sick day', '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK24', 'AC', 'Parental leave', '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK24', 'HK', 'Parental leave', '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK24', 'PROSA', 'Parental leave', '2020-01-01'),
    ('SENIOR_DAY', 'SLS_0550', 'OK24', 'AC', 'Senior day', '2020-01-01'),
    ('SENIOR_DAY', 'SLS_0550', 'OK24', 'HK', 'Senior day', '2020-01-01'),
    ('SENIOR_DAY', 'SLS_0550', 'OK24', 'PROSA', 'Senior day', '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK24', 'AC', 'Leave without pay', '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK24', 'HK', 'Leave without pay', '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK24', 'PROSA', 'Leave without pay', '2020-01-01'),
    ('CHILD_SICK_DAY_2', 'SLS_0531', 'OK24', 'AC', 'Childs 2nd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_2', 'SLS_0531', 'OK24', 'HK', 'Childs 2nd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_2', 'SLS_0531', 'OK24', 'PROSA', 'Childs 2nd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_3', 'SLS_0532', 'OK24', 'AC', 'Childs 3rd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_3', 'SLS_0532', 'OK24', 'HK', 'Childs 3rd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_3', 'SLS_0532', 'OK24', 'PROSA', 'Childs 3rd sick day', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK24', 'AC', 'Special holiday allowance', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK24', 'HK', 'Special holiday allowance', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK24', 'PROSA', 'Special holiday allowance', '2020-01-01'),
    ('LEAVE_WITH_PAY', 'SLS_0565', 'OK24', 'AC', 'Leave with pay', '2020-01-01'),
    ('LEAVE_WITH_PAY', 'SLS_0565', 'OK24', 'HK', 'Leave with pay', '2020-01-01'),
    ('LEAVE_WITH_PAY', 'SLS_0565', 'OK24', 'PROSA', 'Leave with pay', '2020-01-01'),
    -- Flex payout
    ('FLEX_PAYOUT', 'SLS_0610', 'OK24', 'AC', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK24', 'HK', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK24', 'PROSA', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    -- On-call duty (rådighedsvagt)
    ('ON_CALL_DUTY', 'SLS_0710', 'OK24', 'AC', 'On-call duty compensation', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK24', 'HK', 'On-call duty compensation', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK24', 'PROSA', 'On-call duty compensation', '2020-01-01'),
    -- Call-in work (tilkald) — HK/PROSA enabled, AC disabled but mapped for completeness
    ('CALL_IN_WORK', 'SLS_0810', 'OK24', 'AC', 'Call-in work compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK24', 'HK', 'Call-in work compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK24', 'PROSA', 'Call-in work compensation', '2020-01-01'),
    -- Travel time (rejsetid)
    ('TRAVEL_WORK', 'SLS_0820', 'OK24', 'AC', 'Working travel time', '2020-01-01'),
    ('TRAVEL_WORK', 'SLS_0820', 'OK24', 'HK', 'Working travel time', '2020-01-01'),
    ('TRAVEL_WORK', 'SLS_0820', 'OK24', 'PROSA', 'Working travel time', '2020-01-01'),
    ('TRAVEL_NON_WORK', 'SLS_0830', 'OK24', 'AC', 'Non-working travel time', '2020-01-01'),
    ('TRAVEL_NON_WORK', 'SLS_0830', 'OK24', 'HK', 'Non-working travel time', '2020-01-01'),
    ('TRAVEL_NON_WORK', 'SLS_0830', 'OK24', 'PROSA', 'Non-working travel time', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- Seed OK26 wage type mappings (identical to OK24 for now)
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('NORMAL_HOURS', 'SLS_0110', 'OK26', 'AC', 'Normal working hours', '2020-01-01'),
    ('NORMAL_HOURS', 'SLS_0110', 'OK26', 'HK', 'Normal working hours', '2020-01-01'),
    ('NORMAL_HOURS', 'SLS_0110', 'OK26', 'PROSA', 'Normal working hours', '2020-01-01'),
    ('OVERTIME_50', 'SLS_0210', 'OK26', 'HK', 'Overtime at 50% supplement', '2020-01-01'),
    ('OVERTIME_50', 'SLS_0210', 'OK26', 'PROSA', 'Overtime at 50% supplement', '2020-01-01'),
    ('OVERTIME_100', 'SLS_0220', 'OK26', 'HK', 'Overtime at 100% supplement', '2020-01-01'),
    ('OVERTIME_100', 'SLS_0220', 'OK26', 'PROSA', 'Overtime at 100% supplement', '2020-01-01'),
    ('MERARBEJDE', 'SLS_0310', 'OK26', 'AC', 'Extra work (merarbejde)', '2020-01-01'),
    ('EVENING_SUPPLEMENT', 'SLS_0410', 'OK26', 'HK', 'Evening supplement 17-23', '2020-01-01'),
    ('EVENING_SUPPLEMENT', 'SLS_0410', 'OK26', 'PROSA', 'Evening supplement 17-23', '2020-01-01'),
    ('NIGHT_SUPPLEMENT', 'SLS_0420', 'OK26', 'HK', 'Night supplement 23-06', '2020-01-01'),
    ('NIGHT_SUPPLEMENT', 'SLS_0420', 'OK26', 'PROSA', 'Night supplement 23-06', '2020-01-01'),
    ('WEEKEND_SUPPLEMENT', 'SLS_0430', 'OK26', 'HK', 'Weekend supplement', '2020-01-01'),
    ('WEEKEND_SUPPLEMENT', 'SLS_0430', 'OK26', 'PROSA', 'Weekend supplement', '2020-01-01'),
    ('HOLIDAY_SUPPLEMENT', 'SLS_0440', 'OK26', 'HK', 'Public holiday supplement', '2020-01-01'),
    ('HOLIDAY_SUPPLEMENT', 'SLS_0440', 'OK26', 'PROSA', 'Public holiday supplement', '2020-01-01'),
    ('VACATION', 'SLS_0510', 'OK26', 'AC', 'Vacation', '2020-01-01'),
    ('VACATION', 'SLS_0510', 'OK26', 'HK', 'Vacation', '2020-01-01'),
    ('VACATION', 'SLS_0510', 'OK26', 'PROSA', 'Vacation', '2020-01-01'),
    ('CARE_DAY', 'SLS_0520', 'OK26', 'AC', 'Care day', '2020-01-01'),
    ('CARE_DAY', 'SLS_0520', 'OK26', 'HK', 'Care day', '2020-01-01'),
    ('CARE_DAY', 'SLS_0520', 'OK26', 'PROSA', 'Care day', '2020-01-01'),
    ('CHILD_SICK_DAY', 'SLS_0530', 'OK26', 'AC', 'Childs 1st sick day', '2020-01-01'),
    ('CHILD_SICK_DAY', 'SLS_0530', 'OK26', 'HK', 'Childs 1st sick day', '2020-01-01'),
    ('CHILD_SICK_DAY', 'SLS_0530', 'OK26', 'PROSA', 'Childs 1st sick day', '2020-01-01'),
    -- The child's call-home day (OK26 only; QUAL-236): an unmapped line is skipped by payroll, so
    -- every agreement that can carry one has its row.
    -- shortcut(QUAL-249): the call-home day is exported under the child's first sick day's code SLS_0530, provisional; upgrade when the Phase B payroll experts name its wage type (R-16)
    ('CHILD_SICK_CALL_HOME', 'SLS_0530', 'OK26', 'AC', 'Childs sick day, call-home hours', '2020-01-01'),
    ('CHILD_SICK_CALL_HOME', 'SLS_0530', 'OK26', 'HK', 'Childs sick day, call-home hours', '2020-01-01'),
    ('CHILD_SICK_CALL_HOME', 'SLS_0530', 'OK26', 'PROSA', 'Childs sick day, call-home hours', '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK26', 'AC', 'Parental leave', '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK26', 'HK', 'Parental leave', '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK26', 'PROSA', 'Parental leave', '2020-01-01'),
    ('SENIOR_DAY', 'SLS_0550', 'OK26', 'AC', 'Senior day', '2020-01-01'),
    ('SENIOR_DAY', 'SLS_0550', 'OK26', 'HK', 'Senior day', '2020-01-01'),
    ('SENIOR_DAY', 'SLS_0550', 'OK26', 'PROSA', 'Senior day', '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK26', 'AC', 'Leave without pay', '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK26', 'HK', 'Leave without pay', '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK26', 'PROSA', 'Leave without pay', '2020-01-01'),
    ('CHILD_SICK_DAY_2', 'SLS_0531', 'OK26', 'AC', 'Childs 2nd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_2', 'SLS_0531', 'OK26', 'HK', 'Childs 2nd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_2', 'SLS_0531', 'OK26', 'PROSA', 'Childs 2nd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_3', 'SLS_0532', 'OK26', 'AC', 'Childs 3rd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_3', 'SLS_0532', 'OK26', 'HK', 'Childs 3rd sick day', '2020-01-01'),
    ('CHILD_SICK_DAY_3', 'SLS_0532', 'OK26', 'PROSA', 'Childs 3rd sick day', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK26', 'AC', 'Special holiday allowance', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK26', 'HK', 'Special holiday allowance', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK26', 'PROSA', 'Special holiday allowance', '2020-01-01'),
    ('LEAVE_WITH_PAY', 'SLS_0565', 'OK26', 'AC', 'Leave with pay', '2020-01-01'),
    ('LEAVE_WITH_PAY', 'SLS_0565', 'OK26', 'HK', 'Leave with pay', '2020-01-01'),
    ('LEAVE_WITH_PAY', 'SLS_0565', 'OK26', 'PROSA', 'Leave with pay', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK26', 'AC', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK26', 'HK', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK26', 'PROSA', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    -- On-call duty (rådighedsvagt)
    ('ON_CALL_DUTY', 'SLS_0710', 'OK26', 'AC', 'On-call duty compensation', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK26', 'HK', 'On-call duty compensation', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK26', 'PROSA', 'On-call duty compensation', '2020-01-01'),
    -- Call-in work (tilkald)
    ('CALL_IN_WORK', 'SLS_0810', 'OK26', 'AC', 'Call-in work compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK26', 'HK', 'Call-in work compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK26', 'PROSA', 'Call-in work compensation', '2020-01-01'),
    -- Travel time (rejsetid)
    ('TRAVEL_WORK', 'SLS_0820', 'OK26', 'AC', 'Working travel time', '2020-01-01'),
    ('TRAVEL_WORK', 'SLS_0820', 'OK26', 'HK', 'Working travel time', '2020-01-01'),
    ('TRAVEL_WORK', 'SLS_0820', 'OK26', 'PROSA', 'Working travel time', '2020-01-01'),
    ('TRAVEL_NON_WORK', 'SLS_0830', 'OK26', 'AC', 'Non-working travel time', '2020-01-01'),
    ('TRAVEL_NON_WORK', 'SLS_0830', 'OK26', 'HK', 'Non-working travel time', '2020-01-01'),
    ('TRAVEL_NON_WORK', 'SLS_0830', 'OK26', 'PROSA', 'Non-working travel time', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- ============================================================
-- SPRINT 3: Actor tracking and audit log
-- ============================================================

-- Add actor tracking columns to events table
ALTER TABLE events ADD COLUMN IF NOT EXISTS actor_id TEXT;
ALTER TABLE events ADD COLUMN IF NOT EXISTS actor_role TEXT;
ALTER TABLE events ADD COLUMN IF NOT EXISTS correlation_id UUID;
CREATE INDEX IF NOT EXISTS idx_events_actor_id ON events(actor_id);
CREATE INDEX IF NOT EXISTS idx_events_correlation_id ON events(correlation_id);

-- Append-only audit log
CREATE TABLE IF NOT EXISTS audit_log (
    log_id          BIGSERIAL    PRIMARY KEY,
    timestamp       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    actor_id        TEXT,
    actor_role      TEXT,
    action          TEXT         NOT NULL,
    resource        TEXT         NOT NULL,
    resource_id     TEXT,
    correlation_id  UUID,
    http_method     TEXT,
    http_path       TEXT,
    http_status     INT,
    result          TEXT         NOT NULL DEFAULT 'success',
    details         JSONB,
    ip_address      TEXT
);
CREATE INDEX IF NOT EXISTS idx_audit_log_actor ON audit_log(actor_id);
CREATE INDEX IF NOT EXISTS idx_audit_log_correlation ON audit_log(correlation_id);
CREATE INDEX IF NOT EXISTS idx_audit_log_timestamp ON audit_log(timestamp);

-- ============================================================
-- SPRINT 6: RBAC, Organizational Hierarchy, Period Approval
-- ============================================================

-- Organization hierarchy (MAO -> Organisation). S92 flatten (ADR-035): the former
-- 4-tier MINISTRY/STYRELSE/AFDELING/TEAM tree collapses to 2 levels — MINISTRY -> MAO
-- (Ministeransvarsområde, root), STYRELSE -> ORGANISATION (the smallest authority unit),
-- AFDELING/TEAM removed as org rows (their members re-point UP to the parent ORGANISATION;
-- the former unit name lands on employee_profiles.enhed_label as display-only metadata).
CREATE TABLE IF NOT EXISTS organizations (
    org_id              TEXT        PRIMARY KEY,
    org_name            TEXT        NOT NULL,
    org_type            TEXT        NOT NULL CHECK (org_type IN ('MAO', 'ORGANISATION')),
    parent_org_id       TEXT        REFERENCES organizations(org_id),
    materialized_path   TEXT        NOT NULL,
    agreement_code      TEXT        NOT NULL DEFAULT 'AC',
    ok_version          TEXT        NOT NULL DEFAULT 'OK24',
    is_active           BOOLEAN     NOT NULL DEFAULT TRUE,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_org_parent ON organizations(parent_org_id);
CREATE INDEX IF NOT EXISTS idx_org_path ON organizations USING btree (materialized_path text_pattern_ops);
CREATE INDEX IF NOT EXISTS idx_org_type ON organizations(org_type);

-- ── Sprint 103 (ADR-038 / Enhedsspor Phase 1a): the unit hierarchy ──
-- The org-unit tree's DEEP levels (direktion → omrade → kontor → team → enhed) live here,
-- BENEATH each Organisation (ADR-038 D1: `organizations` stays the MAO+Organisation
-- authority/payroll anchor; `units` is structure-only). A unit belongs to exactly ONE
-- ORGANISATION-typed org (organisation_id, IMMUTABLE per row) and nests via parent_unit_id
-- (NULL = a top-level unit directly under the Organisation). The level is DERIVED (depth in
-- the unit sub-tree) — NO stored level/path (S100 enhed precedent). The strict CHILD
-- type-ordering (organisation→direktion→omrade→kontor→team→enhed) is APP-enforced under the
-- per-Organisation `unit-org-` advisory lock (a CHECK can't cross-reference the parent type).
-- ZERO subtree scope (ADR-038 D5): `units`/`unit_id`/`unit_leaders` enter NO scope path —
-- role-scope stays anchored at the Organisation (`primary_org_id` / CoversOrg exact-match). A
-- unit's designated leaders (`unit_leaders`) carry an EXCEPTION approval path over the unit's
-- OWN direct members (ADR-038 D4), wired in S104 with the units CRUD + the authority extension.
-- Replaces the S97/S100 `enheder`/`user_enheder` model (greenfield reseed, ADR-038 D9).
CREATE TABLE IF NOT EXISTS units (
    unit_id          UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    organisation_id  TEXT         NOT NULL REFERENCES organizations(org_id),
    parent_unit_id   UUID         NULL REFERENCES units(unit_id),
    type             TEXT         NOT NULL CHECK (type IN ('direktion','omrade','kontor','team','enhed')),
    name             TEXT         NOT NULL,
    deleted_at       TIMESTAMPTZ  NULL,
    version          BIGINT       NOT NULL DEFAULT 1,
    created_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
-- Active-name dedup: at most one ACTIVE unit per (Organisation, parent, lower(name)) —
-- sibling-scoped + case-insensitive (a name may repeat under different parents). COALESCE on
-- parent_unit_id so top-level (NULL-parent) siblings dedup too (NULLs are distinct otherwise).
-- Partial: soft-deleted names are recreatable.
CREATE UNIQUE INDEX IF NOT EXISTS idx_units_active_name
    ON units (organisation_id, COALESCE(parent_unit_id, '00000000-0000-0000-0000-000000000000'::uuid), lower(name))
    WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS idx_units_org ON units (organisation_id);
CREATE INDEX IF NOT EXISTS idx_units_parent ON units (parent_unit_id);

-- Users (replaces hardcoded test users)
CREATE TABLE IF NOT EXISTS users (
    user_id             TEXT        PRIMARY KEY,
    username            TEXT        NOT NULL UNIQUE,
    password_hash       TEXT        NOT NULL,
    display_name        TEXT        NOT NULL,
    email               TEXT,
    -- S95 / ADR-035 slice 4 — ORGANISATION-HOME INVARIANT: a user's primary_org_id MUST
    -- reference an ORGANISATION-typed org (employees live on Organisations, not MAOs — the
    -- flat-authority model). This is enforced at the APPLICATION layer (AdminEndpoints user
    -- create POST + transfer PUT reject a non-ORGANISATION primary_org) — a DB CHECK cannot
    -- cross-reference organizations.org_type from users without a trigger, and we keep raw-SQL
    -- seeds (this file + the demo) bypassing it by design. The seed users below all sit on
    -- ORGANISATION-typed STY0x orgs, so they comply. The user's Organisation IS this column
    -- (the reporting "tree root" of every user == primary_org_id — the tree-WALK was retired).
    primary_org_id      TEXT        NOT NULL REFERENCES organizations(org_id),
    -- S103 / ADR-038 D2 — the deep structural home: the user's single unit at any depth
    -- (NULL = homed directly at the Organisation, e.g. org-level admins/directors). The
    -- always-present primary_org_id above is the derived/denormalized Organisation ancestor
    -- (set directly when unit_id IS NULL, else = the unit's organisation_id) — the authority/
    -- payroll/config/JWT anchor (ADR-038 D1; ~100 consumers read it unchanged) and the cache of the
    -- user's current user_organisations row; the organisation's dated history is user_organisations
    -- (S148 C-13, ADR-040 D4). unit_id itself
    -- carries NO scope (ADR-038 D5). The Organisation-home invariant on primary_org_id is
    -- unchanged (app-enforced); the unit-derive logic lands in S104 with the units CRUD.
    unit_id             UUID        NULL REFERENCES units(unit_id),
    agreement_code      TEXT        NOT NULL DEFAULT 'AC',
    ok_version          TEXT        NOT NULL DEFAULT 'OK24',
    employment_category TEXT        NOT NULL DEFAULT 'Standard',
    is_active           BOOLEAN     NOT NULL DEFAULT TRUE,
    -- S70 / ADR-033 slice 3a leaver columns — full semantics in the
    -- 's70-employment-end-date' annotation + legacy-ALTER block near EOF
    -- (the inline columns serve greenfield; the guarded ALTER serves legacy DBs).
    employment_end_date  DATE       NULL,
    end_date_deactivated BOOLEAN    NOT NULL DEFAULT FALSE,
    version             BIGINT      NOT NULL DEFAULT 1,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_users_org ON users(primary_org_id);
CREATE INDEX IF NOT EXISTS idx_users_username ON users(username);
CREATE INDEX IF NOT EXISTS idx_users_unit ON users(unit_id);

-- ── Phase 4d-3 Part 1 (Sprint 31): employee_profiles authoritative store ──
-- Surrogate UUID PK + pre-baked versioning columns (effective_from / effective_to /
-- partial-unique-index / history-unique-index / version) so S32 needs ZERO schema
-- migration to start emitting closed predecessors. S31 reads/writes only live rows
-- (effective_to IS NULL); S32 activates the multi-row history path. Mirrors S29
-- wage_type_mappings precedent.
CREATE TABLE IF NOT EXISTS employee_profiles (
    profile_id          UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL REFERENCES users(user_id),
    part_time_fraction  NUMERIC(4,3) NOT NULL DEFAULT 1.000,
    position            TEXT        NULL,
    effective_from      DATE        NOT NULL DEFAULT '0001-01-01',
    effective_to        DATE        NULL,
    version             BIGINT      NOT NULL DEFAULT 1,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Partial-unique-index: at most one live (open) row per employee. Forward-compat
-- for S32 supersession routing (Case B closes predecessor + opens new live row).
CREATE UNIQUE INDEX IF NOT EXISTS idx_employee_profiles_live
    ON employee_profiles (employee_id)
    WHERE effective_to IS NULL;

-- History-unique-index: at most one row per (employee_id, effective_from). Forward-
-- compat for S32 history INSERTs at distinct effective_from values.
CREATE UNIQUE INDEX IF NOT EXISTS idx_employee_profiles_history
    ON employee_profiles (employee_id, effective_from);

-- S137 / ADR-040 D4 (TASK-13704) — employment_category is a DATED column on
-- employee_profiles so "what category was this employee in March?" is answerable
-- (before S137 the value lived only as a LIVE column on users). ADD COLUMN
-- IF NOT EXISTS at file scope (the S59 birth_date / S74 ALTER-in-segment idiom):
-- the base CREATE above is untouched, so greenfield and legacy DBs converge on the
-- same shape here. The HISTORY-covering backfill for legacy rows lives in the
-- ledger-guarded S137-PROFILE-CATEGORY-SEGMENT near the bottom of this file.
--
-- S138 / TASK-13804 (Increment 3) — NOT NULL, reversing the S137 nullable posture.
-- S137 landed the column NULLABLE on purpose: only the four INSERT paths had been
-- taught to fill it, so the ruled fail-safe was "a missed write must never crash a
-- read" — every read did COALESCE(dated, live) and a NULL cell degraded to the
-- employee's live users.employment_category. S138 makes the category an EDITABLE
-- dated field (the temporal writer stores it on EVERY row it writes, in every
-- router case), and from that moment the dated value may LEGITIMATELY differ from
-- the live one — a backdated change is a new dated row, and users.employment_category
-- is only the cache of the row covering TODAY. A fail-safe that substitutes the live
-- value would therefore MISLABEL history instead of rescuing it, so the posture flips
-- to the house default: fail at INSERT (23502), loudly, where the bug is.
--
-- The greenfield path is what this statement serves: employee_profiles is EMPTY when
-- init.sql runs (the app-boot EmployeeProfileSeeder populates it, category included),
-- so ADD COLUMN ... NOT NULL is accepted. On a database that already carries the
-- column (any post-S137 DB) this is an IF NOT EXISTS no-op and the tightening is done
-- by the ledger-guarded S138-PROFILE-CATEGORY-NOTNULL-SEGMENT at the bottom of this
-- file, AFTER the S137 backfill and its fail-loud census. CONSEQUENCE, recorded
-- deliberately: a PRE-S137 database that still holds employee_profiles rows must be
-- carried through the S137 release (or reseeded — the pre-launch runbook path) before
-- this file is applied; PostgreSQL refuses ADD COLUMN ... NOT NULL on a non-empty
-- table, and that refusal is loud and immediate, never silent.
ALTER TABLE employee_profiles ADD COLUMN IF NOT EXISTS employment_category TEXT NOT NULL;

-- employee_profile_audit (singular; mirrors wage_type_mapping_audit post-S25
-- shape). version_before + version_after baked into the base CREATE (NOT a
-- separate ALTER) because this table is brand-new in S31. action CHECK includes
-- all 4 values (CREATED/UPDATED/DELETED/SUPERSEDED) up-front even though S31
-- only emits CREATED + UPDATED — S32 will emit SUPERSEDED + DELETED without
-- schema change. No FK on profile_id because supersession + soft-delete create
-- FK-invalidating histories.
CREATE TABLE IF NOT EXISTS employee_profile_audit (
    audit_id        BIGSERIAL    PRIMARY KEY,
    profile_id      UUID         NOT NULL,
    employee_id     TEXT         NOT NULL,
    action          TEXT         NOT NULL CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED')),
    previous_data   JSONB        NULL,
    new_data        JSONB        NULL,
    -- S138 / TASK-13801 (ADR-040 D8 amendment): version_before/version_after are the PROFILE
    -- AGGREGATE token — the OPEN row's version, which every timeline write bumps (a history-only
    -- backdate included) so the GET's ETag is a monotonic per-employee timeline version. A history
    -- row's own version column is never issued to a client and is not what these columns record.
    version_before  BIGINT       NULL,
    version_after   BIGINT       NULL,
    actor_id        TEXT         NOT NULL,
    actor_role      TEXT         NOT NULL,
    timestamp       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_employee_profile_audit_profile_id ON employee_profile_audit (profile_id);
CREATE INDEX IF NOT EXISTS idx_employee_profile_audit_employee_id ON employee_profile_audit (employee_id);

-- schema_migrations ledger entry — documentary for S31 greenfield-only, forward-
-- compat marker if init.sql ever runs against an older database.
INSERT INTO schema_migrations (migration_id, applied_at)
    VALUES ('s31-d3-employee-profile-store', NOW())
    ON CONFLICT (migration_id) DO NOTHING;

-- ── Sprint 103 (ADR-038 / Enhedsspor Phase 1a): unit_leaders ──
-- Explicitly-designated leaders of a unit (the design's `unit.leaderIds` + "promote to
-- leader"). A leader MUST be a member of the unit they lead (user.unit_id == unit_id) —
-- enforced at the COMMAND layer (S104, under the per-Organisation `unit-org-` advisory;
-- removed in-tx when a member's unit_id changes). Multiple peer ("sideordnede") leaders per
-- unit. STRUCTURAL designation, DISTINCT from the reporting edge — `reporting_lines` PRIMARY
-- stays the single canonical edge (ADR-038 D6; NO new pointer column). A designated leader
-- carries an EXCEPTION approval path over the unit's OWN direct members (ADR-038 D4), wired in
-- S104. ZERO subtree scope (D5). Replaces S97 `user_enheder` (greenfield reseed, ADR-038 D9).
CREATE TABLE IF NOT EXISTS unit_leaders (
    unit_id   UUID  NOT NULL REFERENCES units(unit_id)   ON DELETE CASCADE,
    user_id   TEXT  NOT NULL REFERENCES users(user_id)   ON DELETE CASCADE,
    PRIMARY KEY (unit_id, user_id)
);
CREATE INDEX IF NOT EXISTS idx_unit_leaders_user ON unit_leaders (user_id);

-- schema_migrations ledger — S103 greenfield (units/unit_leaders replace enheder/user_enheder
-- + the employee_profiles.enhed_label drop; ADR-038 D9 Enhedsspor Phase 1a).
INSERT INTO schema_migrations (migration_id, applied_at)
    VALUES ('s103-enhedsspor-units', NOW())
    ON CONFLICT (migration_id) DO NOTHING;

-- ── Phase 4e (Sprint 34): user_agreement_codes versioned-history store ──
-- ADR-023 D2 option (b): per-user agreement-code history table so payroll
-- export can perform an effective-date lookup (mirroring S29 wage_type_mappings
-- ADR-018 D14 export-time pattern) instead of relying on the live scalar
-- `users.agreement_code`. 4th application of the established versioned-config
-- pattern (S29 wage_type_mappings, S30 entitlement_configs, S31 employee_profiles).
-- Surrogate UUID PK + effective_from / effective_to / partial-unique-index /
-- history-unique-index / version. S34 activates the full 3-case routing
-- (ADR-020 D2): Case A INSERT v=1 (no live row), Case B same-day UPDATE-
-- in-place (v→v+1), Case C cross-day supersede (close predecessor +
-- INSERT successor at predecessor.Version+1 per S33 Step 7a P1 ETag-
-- monotonicity refinement). Backfill seeder writes 'effective_from = 0001-01-01'
-- (history-covering anchor) so first PUT-after-seed Case-C-supersedes cleanly.
CREATE TABLE IF NOT EXISTS user_agreement_codes (
    assignment_id    UUID         PRIMARY KEY,
    user_id          TEXT         NOT NULL REFERENCES users(user_id),
    agreement_code   TEXT         NOT NULL,
    effective_from   DATE         NOT NULL DEFAULT '0001-01-01',
    effective_to     DATE         NULL,
    version          BIGINT       NOT NULL DEFAULT 1,
    created_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- Partial-unique-index: at most one live (open) row per user. Forward-compat
-- for supersession routing (Case B closes predecessor + opens new live row).
CREATE UNIQUE INDEX IF NOT EXISTS idx_user_agreement_codes_live
    ON user_agreement_codes (user_id) WHERE effective_to IS NULL;

-- History-unique-index: at most one row per (user_id, effective_from). Forward-
-- compat for history INSERTs at distinct effective_from values.
CREATE UNIQUE INDEX IF NOT EXISTS idx_user_agreement_codes_history
    ON user_agreement_codes (user_id, effective_from);

-- user_agreement_codes_audit — mirrors employee_profile_audit shape.
-- version_before + version_after baked into the base CREATE (NOT a separate
-- ALTER) because this table is brand-new in S34. action CHECK includes all 4
-- values (CREATED/UPDATED/DELETED/SUPERSEDED) up-front; DELETED reserved for
-- future (no DELETE path in S34 — SoftDelete dropped per Step 0b BLOCKER 1
-- absorption — harmless dead enum, parallels employee_profile_audit). No FK
-- on assignment_id because supersession creates FK-invalidating histories.
CREATE TABLE IF NOT EXISTS user_agreement_codes_audit (
    audit_id          BIGSERIAL    PRIMARY KEY,
    assignment_id     UUID         NOT NULL,
    user_id           TEXT         NOT NULL,
    action            TEXT         NOT NULL CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED')),
    previous_data     JSONB        NULL,
    new_data          JSONB        NULL,
    -- S138 / TASK-13801 (ADR-040 D8 amendment): version_before/version_after record the AGREEMENT
    -- ROW's own version (this table's existing contract). The CLIENT concurrency token for the
    -- agreement-code timeline is users.version — bumped atomically by the writer on every timeline
    -- write and recorded on the paired users_audit row — never the agreement row version.
    version_before    BIGINT       NULL,
    version_after     BIGINT       NULL,
    actor_id          TEXT         NOT NULL,
    actor_role        TEXT         NOT NULL,
    audit_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_user_agreement_codes_audit_assignment_id
    ON user_agreement_codes_audit (assignment_id);
CREATE INDEX IF NOT EXISTS idx_user_agreement_codes_audit_user_id
    ON user_agreement_codes_audit (user_id);

-- S148 C-13 / ADR-040 D4: the user's organisation as a dated history, in the user_agreement_codes
-- shape (Case A insert, Case B same-day update in place, Case C close-and-open). effective_to is
-- end-exclusive (ADR-018 D8). users.primary_org_id stays the access and JWT anchor (ADR-038 D1) and
-- the cache of the row covering today. effective_from has NO DEFAULT (the one departure from
-- user_agreement_codes): a writer that forgets the date fails at insert, never silently means
-- "since always". No seed rows here; the startup backfill seeder writes them.
CREATE TABLE IF NOT EXISTS user_organisations (
    assignment_id    UUID         PRIMARY KEY,
    user_id          TEXT         NOT NULL REFERENCES users(user_id),
    org_id           TEXT         NOT NULL REFERENCES organizations(org_id),
    effective_from   DATE         NOT NULL,
    effective_to     DATE         NULL,
    version          BIGINT       NOT NULL DEFAULT 1,
    created_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS idx_user_organisations_live
    ON user_organisations (user_id) WHERE effective_to IS NULL;
CREATE UNIQUE INDEX IF NOT EXISTS idx_user_organisations_history
    ON user_organisations (user_id, effective_from);

-- user_organisations_audit: the user_agreement_codes_audit shape. version_before/version_after
-- record the organisation ROW's own version. No FK on assignment_id (supersession creates
-- FK-invalidating histories).
CREATE TABLE IF NOT EXISTS user_organisations_audit (
    audit_id          BIGSERIAL    PRIMARY KEY,
    assignment_id     UUID         NOT NULL,
    user_id           TEXT         NOT NULL,
    action            TEXT         NOT NULL CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED')),
    previous_data     JSONB        NULL,
    new_data          JSONB        NULL,
    version_before    BIGINT       NULL,
    version_after     BIGINT       NULL,
    actor_id          TEXT         NOT NULL,
    actor_role        TEXT         NOT NULL,
    audit_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_user_organisations_audit_assignment_id
    ON user_organisations_audit (assignment_id);
CREATE INDEX IF NOT EXISTS idx_user_organisations_audit_user_id
    ON user_organisations_audit (user_id);

-- schema_migrations ledger entry — documentary for S34 greenfield-only, forward-
-- compat marker if init.sql ever runs against an older database.
INSERT INTO schema_migrations (migration_id, applied_at)
    VALUES ('s34-d1-user-agreement-codes', NOW())
    ON CONFLICT (migration_id) DO NOTHING;

-- ── Phase 4e (Sprint 35): users.version + users_audit ──
-- ADR-018 D7 row-version + If-Match optimistic concurrency on /api/admin/users.
-- 4th application of the established versioned-config pattern (S29 wage_type_mappings,
-- S30 entitlement_configs, S31 employee_profiles, S34 user_agreement_codes). users.version
-- is baked into the base users CREATE (above) — IF NOT EXISTS guards make that a no-op
-- on legacy databases where the users row already exists; the guarded ALTER block at the
-- bottom of this file (S35 / D1) carries the ADD COLUMN path that the IF NOT EXISTS CREATE
-- cannot reach on upgrade. action CHECK enum includes all 4 values
-- (CREATED/UPDATED/DELETED/SUPERSEDED) up-front for forward-compat even though users has
-- no supersession lifecycle today (PUT updates in place; agreement-code supersession lives
-- on the separate user_agreement_codes_audit stream). Matches precedent CHECK enum at
-- employee_profile_audit (L514) + user_agreement_codes_audit (L577). Column name
-- `audit_at` follows the S34 era convention (user_agreement_codes_audit at L584), NOT the
-- S31 era `timestamp` (employee_profile_audit at L521). No FK on user_id because
-- supersession + deletion need to leave audit rows untouched.
CREATE TABLE IF NOT EXISTS users_audit (
    audit_id          BIGSERIAL    PRIMARY KEY,
    user_id           TEXT         NOT NULL,
    action            TEXT         NOT NULL CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED')),
    previous_data     JSONB        NULL,
    new_data          JSONB        NULL,
    version_before    BIGINT       NULL,
    version_after     BIGINT       NULL,
    actor_id          TEXT         NOT NULL,
    actor_role        TEXT         NOT NULL,
    audit_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_users_audit_user_id ON users_audit(user_id);
CREATE INDEX IF NOT EXISTS idx_users_audit_at ON users_audit(audit_at);

-- schema_migrations ledger row owned by the guarded ALTER block at the bottom of the
-- file (S35 / D1). Inserting the ledger row here would short-circuit the ALTER's
-- `IF NOT FOUND THEN RETURN` guard and leave legacy databases without users.version.

-- Role definitions (5 roles)
CREATE TABLE IF NOT EXISTS roles (
    role_id             TEXT        PRIMARY KEY,
    role_name           TEXT        NOT NULL,
    description         TEXT,
    hierarchy_level     INT         NOT NULL,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Role assignments with organizational scope
CREATE TABLE IF NOT EXISTS role_assignments (
    assignment_id       UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id             TEXT        NOT NULL REFERENCES users(user_id),
    role_id             TEXT        NOT NULL REFERENCES roles(role_id),
    org_id              TEXT        REFERENCES organizations(org_id),
    scope_type          TEXT        NOT NULL CHECK (scope_type IN ('GLOBAL', 'ORG_ONLY')),
    assigned_by         TEXT        NOT NULL,
    assigned_at         TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expires_at          TIMESTAMPTZ,
    is_active           BOOLEAN     NOT NULL DEFAULT TRUE,
    UNIQUE (user_id, role_id, org_id),
    -- S85 / TASK-8501 (P7 privilege-escalation backstop, defense-in-depth). Two additive
    -- CHECKs prevent a future code path from re-opening the grant escalation closed in
    -- AdminEndpoints.cs:
    --   (i) shape: a GLOBAL scope must have a null org and vice versa (a {GLOBAL, non-null org}
    --       row is the escalation shape — RoleScope.CoversOrg treats any GLOBAL as all-org);
    --   (ii) role↔scope: the inherently-global GLOBAL_ADMIN role_id may only be assigned with
    --       a GLOBAL scope (AuthEndpoints maps role_id→the JWT primary role; a GLOBAL_ADMIN row
    --       with a non-GLOBAL scope still mints an effective GlobalAdmin).
    -- Pre-validated against 3,827 live rows (baseline seed + demo): 0 violations.
    CONSTRAINT role_assignments_global_scope_shape CHECK ((scope_type = 'GLOBAL') = (org_id IS NULL)),
    CONSTRAINT role_assignments_global_admin_requires_global CHECK (role_id <> 'GLOBAL_ADMIN' OR scope_type = 'GLOBAL')
);
CREATE INDEX IF NOT EXISTS idx_role_assignments_user ON role_assignments(user_id);
CREATE INDEX IF NOT EXISTS idx_role_assignments_org ON role_assignments(org_id);
CREATE INDEX IF NOT EXISTS idx_role_assignments_role ON role_assignments(role_id);

-- Role assignment audit trail (append-only)
CREATE TABLE IF NOT EXISTS role_assignment_audit (
    audit_id            BIGSERIAL   PRIMARY KEY,
    assignment_id       UUID        NOT NULL,
    action              TEXT        NOT NULL CHECK (action IN ('GRANTED', 'REVOKED', 'EXPIRED', 'MODIFIED')),
    actor_id            TEXT        NOT NULL,
    actor_role          TEXT        NOT NULL,
    details             JSONB,
    timestamp           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_role_audit_assignment ON role_assignment_audit(assignment_id);

-- Local configuration overrides (validated against central constraints)
CREATE TABLE IF NOT EXISTS local_configurations (
    config_id           UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    org_id              TEXT        NOT NULL REFERENCES organizations(org_id),
    config_area         TEXT        NOT NULL CHECK (config_area IN (
        'WORKING_TIME', 'FLEX_RULES', 'ORG_STRUCTURE', 'LOCAL_AGREEMENT', 'OPERATIONAL'
    )),
    config_key          TEXT        NOT NULL,
    config_value        JSONB       NOT NULL,
    effective_from      DATE        NOT NULL,
    effective_to        DATE,
    version             INT         NOT NULL DEFAULT 1,
    agreement_code      TEXT        NOT NULL,
    ok_version          TEXT        NOT NULL,
    created_by          TEXT        NOT NULL,
    approved_by         TEXT,
    approved_at         TIMESTAMPTZ,
    is_active           BOOLEAN     NOT NULL DEFAULT TRUE,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (org_id, config_area, config_key, effective_from, agreement_code, ok_version)
);
CREATE INDEX IF NOT EXISTS idx_local_config_org ON local_configurations(org_id);
CREATE INDEX IF NOT EXISTS idx_local_config_area ON local_configurations(config_area);

-- Local configuration audit trail (append-only)
-- S21 ADR-017 D8: extended action vocabulary for legacy-row migration to profile model.
--   DROPPED_DUPLICATE_AT_MIGRATION  -- legacy row collapsed into a sibling profile (dup of another key)
--   DROPPED_INFORMATIONAL           -- legacy row whose key has no place in the profile model: notes-only, or a key retired since
--   DROPPED_UNKNOWN_KEY             -- legacy row referenced a config_key not in the profile schema
--   MIGRATED_FROM_LEGACY            -- legacy row absorbed into a local_agreement_profiles row
CREATE TABLE IF NOT EXISTS local_configuration_audit (
    audit_id            BIGSERIAL   PRIMARY KEY,
    config_id           UUID        NOT NULL,
    action              TEXT        NOT NULL CHECK (action IN (
        'CREATED', 'MODIFIED', 'DEACTIVATED', 'APPROVED',
        'DROPPED_DUPLICATE_AT_MIGRATION', 'DROPPED_INFORMATIONAL',
        'DROPPED_UNKNOWN_KEY', 'MIGRATED_FROM_LEGACY'
    )),
    previous_value      JSONB,
    new_value           JSONB,
    actor_id            TEXT        NOT NULL,
    actor_role          TEXT        NOT NULL,
    timestamp           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_local_config_audit_config ON local_configuration_audit(config_id);

-- =====================================================================
-- S21 ADR-017: Local agreement configuration as a profile
-- =====================================================================
-- Replaces the per-key patch bag in local_configurations with a typed
-- profile row per (org_id, agreement_code, ok_version) effective period.
-- Schema-level invariant: at most one currently-active profile per
-- (org, agreement_code, ok_version) -- enforced via partial unique index
-- on effective_to IS NULL (ADR-017 D1).
CREATE TABLE IF NOT EXISTS local_agreement_profiles (
    profile_id                          UUID            PRIMARY KEY DEFAULT gen_random_uuid(),
    org_id                              TEXT            NOT NULL REFERENCES organizations(org_id),
    agreement_code                      TEXT            NOT NULL,
    ok_version                          TEXT            NOT NULL,
    effective_from                      DATE            NOT NULL,
    effective_to                        DATE,
    -- Overridable fields: NULL means "inherit central agreement value"
    weekly_norm_hours                   NUMERIC(5,2),
    max_overtime_hours_per_period       NUMERIC(6,2),
    overtime_requires_pre_approval      BOOLEAN,
    -- Flex-settlement and office-hours settings (ADR-043 D6; S148 C-4, C-8, C-9). All nullable with
    -- no DEFAULT: NULL = not set (ADR-017 D1). No upper ceiling on a cap (SEC-033). The cross-column
    -- rule "the OFFICE_HOURS basis needs at least one weekday window" is the write's validation, not a
    -- CHECK; the office-hours sum is the editor's warning, never a refusal (ADR-043 D3). Values whose
    -- machinery arrives later are not in a CHECK.
    flex_settlement_period              TEXT            CHECK (flex_settlement_period IN ('MONTH')),
    flex_cap_test_period                TEXT            CHECK (flex_cap_test_period IN ('MONTH')),
    flex_plus_cap_hours                 NUMERIC(6,2)    CHECK (flex_plus_cap_hours >= 0),
    flex_minus_cap_hours                NUMERIC(6,2)    CHECK (flex_minus_cap_hours >= 0),
    flex_daily_credit_cap_hours         NUMERIC(5,2)    CHECK (flex_daily_credit_cap_hours >= 0),
    flex_above_cap_action               TEXT            CHECK (flex_above_cap_action IN ('FORFEIT', 'PAY_1_1')),
    -- The leaving default (a positive balance forfeited and recorded, a negative one recorded, not
    -- deducted) is PROVISIONAL (ADR-043 provisional item 8).
    flex_leaving_action                 TEXT            CHECK (flex_leaving_action IN ('FORFEIT_POSITIVE_RECORD_NEGATIVE')),
    office_hours_mon_start              TIME,
    office_hours_mon_end                TIME,
    office_hours_tue_start              TIME,
    office_hours_tue_end                TIME,
    office_hours_wed_start              TIME,
    office_hours_wed_end                TIME,
    office_hours_thu_start              TIME,
    office_hours_thu_end                TIME,
    office_hours_fri_start              TIME,
    office_hours_fri_end                TIME,
    paid_absence_credit_basis           TEXT            CHECK (paid_absence_credit_basis IN ('PARAGRAPH_7_NR_2', 'OFFICE_HOURS')),
    -- Metadata
    created_by                          TEXT            NOT NULL,
    created_at                          TIMESTAMPTZ     NOT NULL DEFAULT NOW(),
    CONSTRAINT local_agreement_profiles_office_hours_mon_check CHECK ((office_hours_mon_start IS NULL AND office_hours_mon_end IS NULL) OR (office_hours_mon_start IS NOT NULL AND office_hours_mon_end IS NOT NULL AND office_hours_mon_start < office_hours_mon_end)),
    CONSTRAINT local_agreement_profiles_office_hours_tue_check CHECK ((office_hours_tue_start IS NULL AND office_hours_tue_end IS NULL) OR (office_hours_tue_start IS NOT NULL AND office_hours_tue_end IS NOT NULL AND office_hours_tue_start < office_hours_tue_end)),
    CONSTRAINT local_agreement_profiles_office_hours_wed_check CHECK ((office_hours_wed_start IS NULL AND office_hours_wed_end IS NULL) OR (office_hours_wed_start IS NOT NULL AND office_hours_wed_end IS NOT NULL AND office_hours_wed_start < office_hours_wed_end)),
    CONSTRAINT local_agreement_profiles_office_hours_thu_check CHECK ((office_hours_thu_start IS NULL AND office_hours_thu_end IS NULL) OR (office_hours_thu_start IS NOT NULL AND office_hours_thu_end IS NOT NULL AND office_hours_thu_start < office_hours_thu_end)),
    CONSTRAINT local_agreement_profiles_office_hours_fri_check CHECK ((office_hours_fri_start IS NULL AND office_hours_fri_end IS NULL) OR (office_hours_fri_start IS NOT NULL AND office_hours_fri_end IS NOT NULL AND office_hours_fri_start < office_hours_fri_end))
);
-- ADR-017 D1: at most one active (effective_to IS NULL) profile per scope.
CREATE UNIQUE INDEX IF NOT EXISTS uq_local_agreement_profile_active
    ON local_agreement_profiles (org_id, agreement_code, ok_version)
    WHERE effective_to IS NULL;
CREATE INDEX IF NOT EXISTS idx_local_agreement_profile_org
    ON local_agreement_profiles(org_id);
-- For GET .../history reads: list profiles in reverse chronological order.
CREATE INDEX IF NOT EXISTS idx_local_agreement_profile_history
    ON local_agreement_profiles (org_id, agreement_code, ok_version, effective_from DESC);

-- ADR-017 D8: append-only audit trail for profile lifecycle events.
-- Mirrors a new event type registered by TASK-2103 (DEP-003 EventSerializer).
CREATE TABLE IF NOT EXISTS local_agreement_profile_audit (
    audit_id        BIGSERIAL       PRIMARY KEY,
    profile_id      UUID            NOT NULL,
    action          TEXT            NOT NULL CHECK (action IN (
        'CREATED', 'SUPERSEDED', 'DEACTIVATED', 'MIGRATED_FROM_LEGACY'
    )),
    delta_jsonb     JSONB           NOT NULL,
    actor_id        TEXT            NOT NULL,
    actor_role      TEXT            NOT NULL,
    timestamp       TIMESTAMPTZ     NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_local_profile_audit_profile
    ON local_agreement_profile_audit(profile_id);

-- S148 C-10 / ADR-043 D9: an institution's customary days (a paid day off or a closure day). A list
-- of days, not a value, so a dated table beside the profile, keyed by organisation, not OK version.
-- The day is exactly one of two forms: recurring (month + day) or a single date. A real calendar
-- day (no 30 February) is the write's validation, not a CHECK. valid_to is end-exclusive (ADR-018
-- D8); withdrawal and reinstatement are dated facts, never deletions. agreement_code optionally
-- narrows a custom to one agreement. Payroll reads this read-only and freezes into a month's proof,
-- for each day, the one custom that counts (by precedence) with its paid mode; since S150 TASK-15043
-- payroll sends that frozen list to the rule engine, which credits a paid day off given to everyone (ADR-043 D9).
CREATE TABLE IF NOT EXISTS customary_days (
    custom_id       UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    org_id          TEXT         NOT NULL REFERENCES organizations(org_id),
    agreement_code  TEXT         NULL,
    recurring_month SMALLINT     NULL CHECK (recurring_month BETWEEN 1 AND 12),
    recurring_day   SMALLINT     NULL CHECK (recurring_day BETWEEN 1 AND 31),
    single_date     DATE         NULL,
    kind            TEXT         NOT NULL CHECK (kind IN ('PAID_DAY_OFF', 'CLOSURE_DAY')),
    part            TEXT         NOT NULL CHECK (part IN ('WHOLE_DAY', 'FROM_TIME', 'HOURS')),
    part_from_time  TIME         NULL,
    part_hours      NUMERIC(4,2) NULL CONSTRAINT customary_days_part_hours_positive_check CHECK (part_hours > 0),
    paid_mode       TEXT         NULL CONSTRAINT customary_days_paid_mode_vocabulary_check CHECK (paid_mode IN ('GIVEN_TO_ALL', 'ON_REQUEST')),
    -- ACTIVE or VOIDED. A custom cancelled before it started is VOIDED: the row stays (history is never
    -- deleted) and every reader and the overlap guard skip it. "Not yet started" is the writer's check
    -- against today, not a CHECK (a CHECK cannot read the date).
    status          TEXT         NOT NULL DEFAULT 'ACTIVE' CONSTRAINT customary_days_status_check CHECK (status IN ('ACTIVE', 'VOIDED')),
    valid_from      DATE         NOT NULL,
    valid_to        DATE         NULL,
    version         BIGINT       NOT NULL DEFAULT 1,
    created_by      TEXT         NOT NULL,
    created_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    CONSTRAINT customary_days_one_day_form_check CHECK (
        (single_date IS NOT NULL AND recurring_month IS NULL AND recurring_day IS NULL)
        OR (single_date IS NULL AND recurring_month IS NOT NULL AND recurring_day IS NOT NULL)),
    CONSTRAINT customary_days_part_from_time_check CHECK ((part = 'FROM_TIME') = (part_from_time IS NOT NULL)),
    CONSTRAINT customary_days_part_hours_check CHECK ((part = 'HOURS') = (part_hours IS NOT NULL)),
    CONSTRAINT customary_days_paid_mode_check CHECK ((kind = 'PAID_DAY_OFF') = (paid_mode IS NOT NULL)),
    CONSTRAINT customary_days_valid_to_check CHECK (valid_to IS NULL OR valid_to > valid_from)
);
CREATE INDEX IF NOT EXISTS idx_customary_days_org ON customary_days (org_id);

CREATE TABLE IF NOT EXISTS customary_days_audit (
    audit_id        BIGSERIAL    PRIMARY KEY,
    custom_id       UUID         NOT NULL,
    org_id          TEXT         NOT NULL,
    action          TEXT         NOT NULL CHECK (action IN ('CREATED', 'WITHDRAWN', 'REINSTATED', 'VOIDED')),
    previous_data   JSONB        NULL,
    new_data        JSONB        NULL,
    version_before  BIGINT       NULL,
    version_after   BIGINT       NULL,
    actor_id        TEXT         NOT NULL,
    actor_role      TEXT         NOT NULL,
    timestamp       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_customary_days_audit_custom ON customary_days_audit (custom_id);

-- S148 C-11 / ADR-043 D4: the two facts HR records about a person, dated in the employee_profiles
-- shape. A separate table on purpose: payroll cuts a month where the resolved flex membership
-- changes (it merges those dates with the profile dates), but a regime-only edit, or a NULL to
-- explicit-on edit, is no boundary; as columns of employee_profiles every edit would be an
-- employee-profile change, which payroll treats as a month boundary. NULL = not recorded. Which
-- regime values an agreement allows is the write's validation, not a CHECK. effective_from has NO
-- DEFAULT (the one departure from employee_profiles): a writer that forgets the date fails at insert.
CREATE TABLE IF NOT EXISTS employee_hr_facts (
    facts_id        UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id     TEXT         NOT NULL REFERENCES users(user_id),
    overtime_regime TEXT         NULL CHECK (overtime_regime IN ('OVERTIME', 'EXEMPT', 'CONTRACTUAL', 'DISCRETIONARY', 'NONE')),
    on_flex_scheme  BOOLEAN      NULL,
    effective_from  DATE         NOT NULL,
    effective_to    DATE         NULL,
    -- ACTIVE or VOIDED. A row not yet started that is cancelled is VOIDED: the row stays and every
    -- reader skips it. A voided row leaves both unique indexes below, so it never blocks the person's
    -- open row or a replacement on its own date. "Not yet started" is the writer's check against today.
    status          TEXT         NOT NULL DEFAULT 'ACTIVE' CONSTRAINT employee_hr_facts_status_check CHECK (status IN ('ACTIVE', 'VOIDED')),
    version         BIGINT       NOT NULL DEFAULT 1,
    created_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS idx_employee_hr_facts_live
    ON employee_hr_facts (employee_id) WHERE effective_to IS NULL AND status = 'ACTIVE';
CREATE UNIQUE INDEX IF NOT EXISTS idx_employee_hr_facts_history
    ON employee_hr_facts (employee_id, effective_from) WHERE status = 'ACTIVE';

CREATE TABLE IF NOT EXISTS employee_hr_facts_audit (
    audit_id        BIGSERIAL    PRIMARY KEY,
    facts_id        UUID         NOT NULL,
    employee_id     TEXT         NOT NULL,
    action          TEXT         NOT NULL CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED','VOIDED','REPLACED')),
    previous_data   JSONB        NULL,
    new_data        JSONB        NULL,
    version_before  BIGINT       NULL,
    version_after   BIGINT       NULL,
    actor_id        TEXT         NOT NULL,
    actor_role      TEXT         NOT NULL,
    timestamp       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_employee_hr_facts_audit_facts ON employee_hr_facts_audit (facts_id);
CREATE INDEX IF NOT EXISTS idx_employee_hr_facts_audit_employee ON employee_hr_facts_audit (employee_id);

-- ADR-043 D6 / HRP-029: a manager's exception to the flex cap, for one person and one calendar
-- month. Granted, the month-end cap test of that month removes nothing (the hours above the plus
-- cap stand; OQ-W2e-1 = (b), so a test just before an exit is not changed). Decided by someone
-- with approval authority over the person, never on their own balance (the writer's 403).
-- decided_via / revoked_via record the decider's authority as the writer's in-lock evaluation of
-- the combined predicate found it: MANAGER_PATH (the designated approver, a stand-in or a unit
-- leader) when that predicate held under the locks, else HR_SCOPE (the org-scope arm, LocalHR or
-- above); an actor both arms admit is recorded MANAGER_PATH (the approve route's precedence).
-- A revoke never deletes: the row stays REVOKED with who, how and when, so the table is its own
-- history (no _audit table; S150 W2e-4). At most one ACTIVE row per person and month.
CREATE TABLE IF NOT EXISTS flex_cap_exceptions (
    exception_id    UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id     TEXT         NOT NULL REFERENCES users(user_id),
    year            INT          NOT NULL,
    month           INT          NOT NULL,
    status          TEXT         NOT NULL DEFAULT 'ACTIVE',
    decided_by      TEXT         NOT NULL,
    decided_via     TEXT         NOT NULL,
    decided_at      TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    revoked_by      TEXT         NULL,
    revoked_via     TEXT         NULL,
    revoked_at      TIMESTAMPTZ  NULL,
    version         BIGINT       NOT NULL DEFAULT 1,
    -- The vocabularies, at table level (R-5a-158).
    -- revoked_via is null while the row is ACTIVE, which a CHECK lets through.
    CONSTRAINT flex_cap_exceptions_status_check CHECK (status IN ('ACTIVE', 'REVOKED')),
    CONSTRAINT flex_cap_exceptions_decided_via_check CHECK (decided_via IN ('HR_SCOPE', 'MANAGER_PATH')),
    CONSTRAINT flex_cap_exceptions_revoked_via_check CHECK (revoked_via IN ('HR_SCOPE', 'MANAGER_PATH')),
    -- A month the date type can name (its first day is the worklist hand-off's reach).
    CONSTRAINT flex_cap_exceptions_month_range CHECK (year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12),
    -- The revoke columns are all set exactly when the row is REVOKED.
    CONSTRAINT flex_cap_exceptions_revoke_paired CHECK (
        (status = 'ACTIVE' AND revoked_by IS NULL AND revoked_via IS NULL AND revoked_at IS NULL)
        OR (status = 'REVOKED' AND revoked_by IS NOT NULL AND revoked_via IS NOT NULL AND revoked_at IS NOT NULL))
);
CREATE UNIQUE INDEX IF NOT EXISTS idx_flex_cap_exceptions_active
    ON flex_cap_exceptions (employee_id, year, month) WHERE status = 'ACTIVE';

-- Period approval workflow
CREATE TABLE IF NOT EXISTS approval_periods (
    period_id           UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL,
    org_id              TEXT        NOT NULL REFERENCES organizations(org_id),
    period_start        DATE        NOT NULL,
    period_end          DATE        NOT NULL,
    period_type         TEXT        NOT NULL CHECK (period_type IN ('WEEKLY', 'MONTHLY')),
    status              TEXT        NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED')),
    submitted_at        TIMESTAMPTZ,
    submitted_by        TEXT,
    approved_by         TEXT,
    approved_at         TIMESTAMPTZ,
    rejection_reason    TEXT,
    agreement_code      TEXT        NOT NULL,
    ok_version          TEXT        NOT NULL,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    -- The concurrency token of the month (ADR-019; QUAL-309): approve, reject and reopen send it as
    -- If-Match. Every status change adds 1 (ApprovalPeriodRepository); nothing else changes it.
    version             BIGINT      NOT NULL DEFAULT 1,
    -- The blank weekdays the sender accepted (QUAL-335): the server's own list at the send, empty when
    -- there were none. Each send replaces it, and the return to DRAFT empties it.
    blank_weekdays      DATE[]      NOT NULL DEFAULT '{}',
    UNIQUE (employee_id, period_start, period_end)
);
CREATE INDEX IF NOT EXISTS idx_approval_employee ON approval_periods(employee_id);
CREATE INDEX IF NOT EXISTS idx_approval_org ON approval_periods(org_id);
CREATE INDEX IF NOT EXISTS idx_approval_status ON approval_periods(status);
CREATE INDEX IF NOT EXISTS idx_approval_period ON approval_periods(period_start, period_end);

-- Approval audit trail (append-only)
CREATE TABLE IF NOT EXISTS approval_audit (
    audit_id            BIGSERIAL   PRIMARY KEY,
    period_id           UUID        NOT NULL,
    action              TEXT        NOT NULL CHECK (action IN ('CREATED', 'SUBMITTED', 'APPROVED', 'REJECTED', 'REOPENED')),
    actor_id            TEXT        NOT NULL,
    actor_role          TEXT        NOT NULL,
    comment             TEXT,
    timestamp           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    -- The month's version before and after the action (ADR-019 D8). A first send has no version before.
    version_before      BIGINT      NULL,
    version_after       BIGINT      NULL
);
CREATE INDEX IF NOT EXISTS idx_approval_audit_period ON approval_audit(period_id);

-- ============================================================
-- SPRINT 6 SEED DATA: Roles, Organizations, Test Users
-- ============================================================

-- Seed role definitions
INSERT INTO roles (role_id, role_name, description, hierarchy_level) VALUES
    ('GLOBAL_ADMIN', 'Global Administrator', 'Manages state agreements, operates across all organizations', 1),
    ('LOCAL_ADMIN', 'Local Administrator', 'Configures local settings within central agreement constraints', 2),
    ('LOCAL_HR', 'Local HR Employee', 'Views/edits employee time registrations, org statistics', 3),
    ('LOCAL_LEADER', 'Local Leader', 'Approves/rejects time registration periods, team oversight', 4),
    ('EMPLOYEE', 'Employee', 'Registers own time, views own data', 5)
ON CONFLICT DO NOTHING;

-- Seed test organization hierarchy — two MAOs for multi-tenant testing.
-- S92 flatten (ADR-035): MINISTRY -> MAO (root); STYRELSE -> ORGANISATION (under a MAO);
-- the 5 former AFDELING rows are REMOVED — their members + role_assignments re-point UP
-- to the parent ORGANISATION, and the former unit name becomes display-only enhed_label.
-- materialized_path stays the SAME 2-level strings (now MAO -> ORGANISATION).
-- MAO 1: Finansministeriet (existing)
-- MAO 2: Beskaeftigelsesministeriet (provides cross-institution isolation testing)
INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version) VALUES
    ('MIN01', 'Finansministeriet', 'MAO', NULL, '/MIN01/', 'AC', 'OK24'),
    ('STY01', 'Medarbejder- og Kompetencestyrelsen', 'ORGANISATION', 'MIN01', '/MIN01/STY01/', 'AC', 'OK24'),
    ('STY02', 'Statens IT', 'ORGANISATION', 'MIN01', '/MIN01/STY02/', 'HK', 'OK24'),
    ('STY03', 'Ekonomistyrelsen', 'ORGANISATION', 'MIN01', '/MIN01/STY03/', 'AC', 'OK24'),
    ('MIN02', 'Beskaeftigelsesministeriet', 'MAO', NULL, '/MIN02/', 'AC', 'OK24'),
    ('STY04', 'Styrelsen for Arbejdsmarked og Rekruttering', 'ORGANISATION', 'MIN02', '/MIN02/STY04/', 'AC', 'OK24'),
    ('STY05', 'Arbejdstilsynet', 'ORGANISATION', 'MIN02', '/MIN02/STY05/', 'HK', 'OK24')
ON CONFLICT DO NOTHING;

-- Seed test users (bcrypt hashes for simple dev passwords)
-- ALL users share the same dev password: "password" (bcrypt hash below)
-- Note: These are bcrypt($2a$11$) hashes for development ONLY — never use in production
--
-- User overview (S92 flatten — every user now sits on an ORGANISATION; the former
-- AFDELING-pointed users moved UP to their parent ORGANISATION and carry the former
-- unit name as enhed_label; the two MAO-level admins moved DOWN to the first
-- ORGANISATION under their MAO. The "Org" column below is the post-flatten reality):
-- ┌─────────┬──────────────────────────────┬──────────────┬─────────┬───────┬───────────────────┐
-- │ User    │ Name                         │ Role         │ Org     │ Agr.  │ enhed_label       │
-- ├─────────┼──────────────────────────────┼──────────────┼─────────┼───────┼───────────────────┤
-- │ admin01 │ Anna Vestergaard             │ GLOBAL_ADMIN │ STY01   │ AC    │ (none — was MIN01)│
-- │ admin02 │ Bo Kristensen                │ GLOBAL_ADMIN │ STY04   │ AC    │ (none — was MIN02)│
-- │ ladm01  │ Christine Dahl               │ LOCAL_ADMIN  │ STY02   │ HK    │ (none)            │
-- │ ladm02  │ Daniel Friis                 │ LOCAL_ADMIN  │ STY05   │ HK    │ (none)            │
-- │ hr01    │ Eva Mortensen                │ LOCAL_HR     │ STY02   │ HK    │ (none)            │
-- │ hr02    │ Frederik Bak                 │ LOCAL_HR     │ STY04   │ AC    │ (none)            │
-- │ mgr01   │ Gitte Holm                   │ LOCAL_LEADER │ STY02   │ HK    │ IT-Drift          │
-- │ mgr02   │ Henrik Noergaard             │ LOCAL_LEADER │ STY05   │ HK    │ Tilsyn Nord       │
-- │ mgr03   │ Ida Soerensen                │ LOCAL_LEADER │ STY01   │ AC    │ (none)            │
-- │ emp001  │ Jesper Andersen              │ EMPLOYEE     │ STY01   │ AC    │ (none)            │
-- │ emp002  │ Karen Nielsen                │ EMPLOYEE     │ STY02   │ HK    │ IT-Drift          │
-- │ emp003  │ Lars Pedersen                │ EMPLOYEE     │ STY02   │ PROSA │ Systemudvikling   │
-- │ emp004  │ Mette Hansen                 │ EMPLOYEE     │ STY03   │ AC    │ (none)            │
-- │ emp005  │ Niels Joergensen             │ EMPLOYEE     │ STY02   │ HK    │ IT-Drift          │
-- │ emp006  │ Olivia Madsen                │ EMPLOYEE     │ STY04   │ AC    │ (none)            │
-- │ emp007  │ Peter Larsen                 │ EMPLOYEE     │ STY05   │ HK    │ Tilsyn Nord       │
-- │ emp008  │ Rikke Thomsen                │ EMPLOYEE     │ STY05   │ HK    │ Tilsyn Syd        │
-- │ emp009  │ Soeren Jensen                │ EMPLOYEE     │ STY04   │ AC    │ Forskning og Analyse│
-- │ emp010  │ Tina Christensen             │ EMPLOYEE     │ STY02   │ PROSA │ Systemudvikling   │
-- └─────────┴──────────────────────────────┴──────────────┴─────────┴───────┴───────────────────┘
INSERT INTO users (user_id, username, password_hash, display_name, email, primary_org_id, agreement_code, ok_version) VALUES
    ('admin01', 'admin01', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Anna Vestergaard', 'anna.vestergaard@fm.dk', 'STY01', 'AC', 'OK24'),
    ('admin02', 'admin02', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Bo Kristensen', 'bo.kristensen@bm.dk', 'STY04', 'AC', 'OK24'),
    ('ladm01', 'ladm01', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Christine Dahl', 'christine.dahl@statens-it.dk', 'STY02', 'HK', 'OK24'),
    ('ladm02', 'ladm02', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Daniel Friis', 'daniel.friis@at.dk', 'STY05', 'HK', 'OK24'),
    ('hr01', 'hr01', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Eva Mortensen', 'eva.mortensen@fm.dk', 'STY02', 'HK', 'OK24'),
    ('hr02', 'hr02', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Frederik Bak', 'frederik.bak@bm.dk', 'STY04', 'AC', 'OK24'),
    ('mgr01', 'mgr01', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Gitte Holm', 'gitte.holm@statens-it.dk', 'STY02', 'HK', 'OK24'),
    ('mgr02', 'mgr02', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Henrik Noergaard', 'henrik.noergaard@at.dk', 'STY05', 'HK', 'OK24'),
    ('mgr03', 'mgr03', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Ida Soerensen', 'ida.soerensen@mfk.dk', 'STY01', 'AC', 'OK24'),
    ('emp001', 'emp001', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Jesper Andersen', 'jesper.andersen@mfk.dk', 'STY01', 'AC', 'OK24'),
    ('emp002', 'emp002', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Karen Nielsen', 'karen.nielsen@statens-it.dk', 'STY02', 'HK', 'OK24'),
    ('emp003', 'emp003', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Lars Pedersen', 'lars.pedersen@statens-it.dk', 'STY02', 'PROSA', 'OK24'),
    ('emp004', 'emp004', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Mette Hansen', 'mette.hansen@oes.dk', 'STY03', 'AC', 'OK24'),
    ('emp005', 'emp005', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Niels Joergensen', 'niels.joergensen@statens-it.dk', 'STY02', 'HK', 'OK24'),
    ('emp006', 'emp006', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Olivia Madsen', 'olivia.madsen@star.dk', 'STY04', 'AC', 'OK24'),
    ('emp007', 'emp007', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Peter Larsen', 'peter.larsen@at.dk', 'STY05', 'HK', 'OK24'),
    ('emp008', 'emp008', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Rikke Thomsen', 'rikke.thomsen@at.dk', 'STY05', 'HK', 'OK24'),
    ('emp009', 'emp009', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Soeren Jensen', 'soeren.jensen@star.dk', 'STY04', 'AC', 'OK24'),
    ('emp010', 'emp010', '$2a$11$9d/J80pl7VKKjtWsSqJdPuvJqBL/3sYomNGgL.TdUKq2Aw0e6k0Te', 'Tina Christensen', 'tina.christensen@statens-it.dk', 'STY02', 'PROSA', 'OK24')
ON CONFLICT DO NOTHING;

-- ── Sprint 103 (ADR-038 / Enhedsspor Phase 1a): demo unit tree ──
-- A modest unit hierarchy under STY02 (Statens IT) exercising the new model: a 4-level
-- direktion→omrade→kontor→team chain + memberships + a designated unit leader. The rest of
-- the demo users stay unit_id NULL (homed directly at their Organisation — the ADR-038 D2
-- NULL case). Fixed UUIDs for reseed determinism. (The full design org tree + the units CRUD
-- that mutates this live ship in S104 / Phase 3.)
INSERT INTO units (unit_id, organisation_id, parent_unit_id, type, name) VALUES
    ('000000d0-0000-0000-0000-000000000001', 'STY02', NULL,                                   'direktion', 'Direktion'),
    ('000000d0-0000-0000-0000-000000000002', 'STY02', '000000d0-0000-0000-0000-000000000001', 'omrade',    'Driftsomraadet'),
    ('000000d0-0000-0000-0000-000000000003', 'STY02', '000000d0-0000-0000-0000-000000000002', 'kontor',    'IT-Drift'),
    ('000000d0-0000-0000-0000-000000000004', 'STY02', '000000d0-0000-0000-0000-000000000003', 'team',      'Team Infrastruktur')
ON CONFLICT DO NOTHING;

-- Memberships: mgr01 leads IT-Drift (a member of it); emp002 is a direct member of IT-Drift;
-- emp005 + emp010 sit in the team beneath it. (primary_org_id stays STY02 for all — the
-- derived anchor; the runtime derive-on-assign logic lands in S104.)
UPDATE users SET unit_id = '000000d0-0000-0000-0000-000000000003' WHERE user_id IN ('mgr01','emp002');
UPDATE users SET unit_id = '000000d0-0000-0000-0000-000000000004' WHERE user_id IN ('emp005','emp010');

-- Designated leader: mgr01 leads IT-Drift (the member-invariant holds — mgr01.unit_id = IT-Drift).
INSERT INTO unit_leaders (unit_id, user_id) VALUES
    ('000000d0-0000-0000-0000-000000000003', 'mgr01')
ON CONFLICT DO NOTHING;

-- Seed role assignments
-- S93 flatten (ADR-035 slice 2, flat role-scope): ORG_AND_DESCENDANTS is dropped. Coverage is now
-- EXACT Organisation-set membership (the union of a user's ORG_ONLY rows; no materialized-path
-- subtree). Every non-GLOBAL row's org_id MUST be an ORGANISATION (never a MAO).
--   * The 2 former MAO-rooted HR scopes EXPAND to explicit per-ORGANISATION rows (coverage-identical
--     to post-S92): hr01->MIN01 becomes hr01->{STY01,STY02,STY03}; hr02->MIN02 becomes
--     hr02->{STY04,STY05}. The expanded rows are distinct org_ids, so UNIQUE(user_id,role_id,org_id)
--     holds.
--   * The 5 Organisation-rooted ORG_AND_DESCENDANTS rows (ladm01->STY02, ladm02->STY05, mgr01->STY02,
--     mgr02->STY05, mgr03->STY01) convert 1:1 to ORG_ONLY.
-- (S92 history: the former AFDELING-keyed org_id values were re-pointed UP onto the parent
-- ORGANISATION; the Organisation is the smallest authority unit.)
-- Global Admins: admin01, admin02 (GLOBAL)
-- Local Admins: ladm01 (Statens IT), ladm02 (Arbejdstilsynet)
-- Local HR: hr01 (Finansministeriet org-set {STY01,STY02,STY03}), hr02 (Beskaeftigelsesministeriet org-set {STY04,STY05})
-- Local Leaders: mgr01 (Statens IT, enhed IT-Drift), mgr02 (Arbejdstilsynet, enhed Tilsyn Nord), mgr03 (MFK/STY01)
-- Employees: emp001-010 on their respective Organisations
INSERT INTO role_assignments (user_id, role_id, org_id, scope_type, assigned_by) VALUES
    ('admin01', 'GLOBAL_ADMIN', NULL, 'GLOBAL', 'system'),
    ('admin02', 'GLOBAL_ADMIN', NULL, 'GLOBAL', 'system'),
    ('ladm01', 'LOCAL_ADMIN', 'STY02', 'ORG_ONLY', 'admin01'),
    ('ladm02', 'LOCAL_ADMIN', 'STY05', 'ORG_ONLY', 'admin02'),
    ('hr01', 'LOCAL_HR', 'STY01', 'ORG_ONLY', 'admin01'),
    ('hr01', 'LOCAL_HR', 'STY02', 'ORG_ONLY', 'admin01'),
    ('hr01', 'LOCAL_HR', 'STY03', 'ORG_ONLY', 'admin01'),
    ('hr02', 'LOCAL_HR', 'STY04', 'ORG_ONLY', 'admin02'),
    ('hr02', 'LOCAL_HR', 'STY05', 'ORG_ONLY', 'admin02'),
    ('mgr01', 'LOCAL_LEADER', 'STY02', 'ORG_ONLY', 'ladm01'),
    ('mgr02', 'LOCAL_LEADER', 'STY05', 'ORG_ONLY', 'ladm02'),
    ('mgr03', 'LOCAL_LEADER', 'STY01', 'ORG_ONLY', 'admin01'),
    ('emp001', 'EMPLOYEE', 'STY01', 'ORG_ONLY', 'mgr03'),
    ('emp002', 'EMPLOYEE', 'STY02', 'ORG_ONLY', 'mgr01'),
    ('emp003', 'EMPLOYEE', 'STY02', 'ORG_ONLY', 'ladm01'),
    ('emp004', 'EMPLOYEE', 'STY03', 'ORG_ONLY', 'admin01'),
    ('emp005', 'EMPLOYEE', 'STY02', 'ORG_ONLY', 'mgr01'),
    ('emp006', 'EMPLOYEE', 'STY04', 'ORG_ONLY', 'hr02'),
    ('emp007', 'EMPLOYEE', 'STY05', 'ORG_ONLY', 'mgr02'),
    ('emp008', 'EMPLOYEE', 'STY05', 'ORG_ONLY', 'ladm02'),
    ('emp009', 'EMPLOYEE', 'STY04', 'ORG_ONLY', 'hr02'),
    ('emp010', 'EMPLOYEE', 'STY02', 'ORG_ONLY', 'ladm01')
ON CONFLICT DO NOTHING;

-- ============================================================
-- SPRINT 9: Skema tables
-- ============================================================

CREATE TABLE IF NOT EXISTS projects (
    project_id      UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    org_id          TEXT        NOT NULL REFERENCES organizations(org_id),
    project_code    TEXT        NOT NULL,
    project_name    TEXT        NOT NULL,
    is_active       BOOLEAN     NOT NULL DEFAULT TRUE,
    sort_order      INT         NOT NULL DEFAULT 0,
    created_by      TEXT        NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (org_id, project_code)
);
CREATE INDEX IF NOT EXISTS idx_projects_org ON projects(org_id);

CREATE TABLE IF NOT EXISTS user_project_selections (
    employee_id     TEXT        NOT NULL,
    project_id      UUID        NOT NULL REFERENCES projects(project_id),
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    -- S72 (TASK-7200, R4): per-user Skema row order. Inline here for greenfield;
    -- legacy DBs gain the column via the guarded 's72-skema-row-preferences-schema'
    -- block near EOF, which also backfills existing rows from the matching
    -- projects.sort_order (duplicates expected — readers tiebreak
    -- ORDER BY sort_order, project_code per SPRINT-72 R4). Placed last so the
    -- greenfield column order matches what the legacy ALTER produces.
    sort_order      INT         NOT NULL DEFAULT 0,
    PRIMARY KEY (employee_id, project_id)
);
CREATE INDEX IF NOT EXISTS idx_user_project_sel_employee ON user_project_selections(employee_id);

-- SPRINT 56 (TASK-5602B): timer feature retired. The check-in/out timer write path
-- (the /api/timer/* endpoints + TimerSessionRepository) was removed; self-recorded work
-- time now lives in work_time_projection (above). This DROP is idempotent — a no-op on a
-- fresh DB (table never created) and a cleanup on existing deployments. Co-landed with the
-- TASK-5605 code removal after a grep-zero check that no code references timer_sessions.
-- NOTE: TimerCheckedIn/TimerCheckedOut events are RETAINED in EventSerializer for historical
-- event replay/backfill (append-only store) — only the table + live write path are dropped.
DROP TABLE IF EXISTS timer_sessions;

CREATE TABLE IF NOT EXISTS absence_type_visibility (
    id              UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    org_id          TEXT        NOT NULL REFERENCES organizations(org_id),
    absence_type    TEXT        NOT NULL,
    is_hidden       BOOLEAN     NOT NULL DEFAULT FALSE,
    set_by          TEXT        NOT NULL,
    set_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (org_id, absence_type)
);
CREATE INDEX IF NOT EXISTS idx_absence_vis_org ON absence_type_visibility(org_id);

-- Alter approval_periods for employee self-approval workflow
ALTER TABLE approval_periods ADD COLUMN IF NOT EXISTS employee_approved_at TIMESTAMPTZ;
ALTER TABLE approval_periods ADD COLUMN IF NOT EXISTS employee_approved_by TEXT;
ALTER TABLE approval_periods ADD COLUMN IF NOT EXISTS employee_deadline DATE;
ALTER TABLE approval_periods ADD COLUMN IF NOT EXISTS manager_deadline DATE;
ALTER TABLE approval_periods DROP CONSTRAINT IF EXISTS approval_periods_status_check;
ALTER TABLE approval_periods ADD CONSTRAINT approval_periods_status_check
    CHECK (status IN ('DRAFT', 'EMPLOYEE_APPROVED', 'SUBMITTED', 'APPROVED', 'REJECTED'));

-- ============================================================
-- SPRINT 7 SEED DATA: Local Configurations
-- ============================================================

-- Seed legacy local configuration rows for Statens IT (STY02): two informational keys,
-- which the profile migrator drops (ADR-017 D4)
INSERT INTO local_configurations (config_id, org_id, config_area, config_key, config_value, effective_from, agreement_code, ok_version, created_by) VALUES
    ('a0000001-0000-0000-0000-000000000002', 'STY02', 'WORKING_TIME', 'PlanningStartDay', '"MONDAY"', '2024-01-01', 'HK', 'OK24', 'ladm01'),
    ('a0000001-0000-0000-0000-000000000003', 'STY02', 'OPERATIONAL', 'ApprovalCutoffDay', '"25"', '2024-01-01', 'HK', 'OK24', 'ladm01')
ON CONFLICT DO NOTHING;

-- ============================================================
-- SPRINT 9 SEED DATA: SICK_DAY wage type + projects
-- ============================================================

-- SICK_DAY wage type mappings (all 3 agreements x 2 OK versions)
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('SICK_DAY', 'SLS_0540', 'OK24', 'AC', 'Sick day', '2020-01-01'),
    ('SICK_DAY', 'SLS_0540', 'OK24', 'HK', 'Sick day', '2020-01-01'),
    ('SICK_DAY', 'SLS_0540', 'OK24', 'PROSA', 'Sick day', '2020-01-01'),
    ('SICK_DAY', 'SLS_0540', 'OK26', 'AC', 'Sick day', '2020-01-01'),
    ('SICK_DAY', 'SLS_0540', 'OK26', 'HK', 'Sick day', '2020-01-01'),
    ('SICK_DAY', 'SLS_0540', 'OK26', 'PROSA', 'Sick day', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- Sample projects for test orgs. S92 flatten: the former AFD01/AFD02 projects re-point
-- to their parent ORGANISATION STY02 (Statens IT) — the afdeling org rows are gone.
--
-- S127 / TASK-12701a — EVERY org now carries a project catalogue, not just STY02.
-- Owner ruling B (REFINEMENT submit-allocation-gate §7): "all organisations should have
-- projects". S127 makes it impossible to send a month to approval unless every worked hour is
-- allocated to a project, and projects are strictly ORG-SCOPED
-- (ProjectRepository.GetByOrgAsync filters on org_id AND is_active). An employee in a
-- project-less org therefore sees an EMPTY project set — not a filtered one — and can never
-- allocate, so the gate would be undeployable against this baseline. Measured before this
-- change: 13 organisations, 2 with any projects; 1,319 of 3,251 active users (41%) sat in a
-- project-less org.
--
-- STY01 is the load-bearing addition: emp001 and mgr03 both live there, and the S127
-- end-to-end test cannot construct an allocated month until STY01 has a project.
--
-- The MAO rows (MIN01/MIN02) exist only as seed data: the API homes nobody at a MAO, and
-- POST /api/projects/{orgId} answers 400 for one.
-- sort_order orders nothing: projects are listed by project_code (ProjectRepository).
-- project_id is omitted throughout (the column defaults to gen_random_uuid(); nothing
-- references a project by id — allocations key on project_code, see SkemaEndpoints.cs:1609).
INSERT INTO projects (org_id, project_code, project_name, sort_order, created_by) VALUES
    ('STY02', 'DRIFT-01', 'Daglig drift', 1, 'ladm01'),
    ('STY02', 'PROJ-ALPHA', 'Projekt Alpha', 2, 'ladm01'),
    ('STY02', 'PROJ-BETA', 'Projekt Beta', 3, 'ladm01'),
    ('STY02', 'SYSDEV-01', 'Systemudvikling', 4, 'ladm01'),
    ('STY02', 'VEDL-01', 'Vedligeholdelse', 5, 'ladm01'),
    -- S127: Medarbejder- og Kompetencestyrelsen (emp001, mgr03, admin01)
    ('STY01', 'DRIFT-01', 'Daglig drift', 1, 'admin01'),
    ('STY01', 'UDV-01', 'Udvikling og implementering', 2, 'admin01'),
    ('STY01', 'ADM-01', 'Administration og ledelse', 3, 'admin01'),
    ('STY01', 'PROJ-01', 'Tvaergaaende projekt', 4, 'admin01'),
    -- S127: Ekonomistyrelsen (emp004)
    ('STY03', 'DRIFT-01', 'Daglig drift', 1, 'admin01'),
    ('STY03', 'UDV-01', 'Udvikling og implementering', 2, 'admin01'),
    ('STY03', 'ADM-01', 'Administration og ledelse', 3, 'admin01'),
    ('STY03', 'PROJ-01', 'Tvaergaaende projekt', 4, 'admin01'),
    -- S127: Styrelsen for Arbejdsmarked og Rekruttering (admin02, hr02, emp006, emp009)
    ('STY04', 'DRIFT-01', 'Daglig drift', 1, 'admin02'),
    ('STY04', 'UDV-01', 'Udvikling og implementering', 2, 'admin02'),
    ('STY04', 'ADM-01', 'Administration og ledelse', 3, 'admin02'),
    ('STY04', 'PROJ-01', 'Tvaergaaende projekt', 4, 'admin02'),
    -- S127: Arbejdstilsynet (ladm02, mgr02, emp007, emp008)
    ('STY05', 'DRIFT-01', 'Daglig drift', 1, 'ladm02'),
    ('STY05', 'UDV-01', 'Udvikling og implementering', 2, 'ladm02'),
    ('STY05', 'ADM-01', 'Administration og ledelse', 3, 'ladm02'),
    ('STY05', 'PROJ-01', 'Tvaergaaende projekt', 4, 'ladm02'),
    -- S127: the two MAO roots (no users home here today — ruling B, future-proofing)
    ('MIN01', 'ADM-01', 'Administration og ledelse', 1, 'admin01'),
    ('MIN01', 'PROJ-01', 'Tvaergaaende projekt', 2, 'admin01'),
    ('MIN02', 'ADM-01', 'Administration og ledelse', 1, 'admin02'),
    ('MIN02', 'PROJ-01', 'Tvaergaaende projekt', 2, 'admin02')
ON CONFLICT DO NOTHING;

-- ============================================================
-- SPRINT 11: Position Registry
-- ============================================================

CREATE TABLE IF NOT EXISTS positions (
    position_code   TEXT        PRIMARY KEY,
    display_label   TEXT        NOT NULL,
    agreement_code  TEXT        NOT NULL,
    is_active       BOOLEAN     NOT NULL DEFAULT true,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Seed initial AC position codes
INSERT INTO positions (position_code, display_label, agreement_code) VALUES
    ('DEPARTMENT_HEAD', 'Kontorchef', 'AC'),
    ('RESEARCHER', 'Forsker', 'AC'),
    ('SPECIALIST', 'Specialkonsulent', 'AC'),
    ('TEACHING_STAFF', 'Undervisningspersonale', 'AC')
ON CONFLICT DO NOTHING;

-- ============================================================
-- SPRINT 11 SEED DATA: Academic agreement wage type mappings
-- ============================================================

-- S37 TASK-3702 Bug #2 absorption (2026-05-21): AC variants wage_type_mappings rewritten to mirror AC base
-- per interim-expert decision. Resolves: (1) CHILD_SICK_1 phantom rows (rule engine emits CHILD_SICK_DAY
-- (AbsenceRule.cs:76, where since S147 TASK-14708 the line's time type is the stored code), not CHILD_SICK_1, so prior AC variant child-sick events silently dropped);
-- (2) MERARBEJDE → SLS_0210 collision with HK/PROSA OVERTIME_50 → SLS_0210 (now both flow to distinct codes);
-- (3) 4 other divergent SLS codes (CARE_DAY/SENIOR_DAY/LEAVE_WITH_PAY/LEAVE_WITHOUT_PAY) realigned to AC base.
-- Bug-with-no-past-impact under pre-launch posture. See SR-AC_RESEARCH-OK24-006 + SR-AC_TEACHING-OK24-006.
-- The variants hold a code for every time type they can produce, on-call and call-in included though their shipped
-- configuration switches both off: payroll refuses a month with a pay line that has no code (QUAL-304).

-- AC_RESEARCH OK24
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('NORMAL_HOURS',      'SLS_0110', 'OK24', 'AC_RESEARCH', 'Normal hours',                       '2020-01-01'),
    ('MERARBEJDE',        'SLS_0310', 'OK24', 'AC_RESEARCH', 'Merarbejde (extra work)',            '2020-01-01'),
    ('VACATION',          'SLS_0510', 'OK24', 'AC_RESEARCH', 'Vacation',                           '2020-01-01'),
    ('SICK_DAY',          'SLS_0540', 'OK24', 'AC_RESEARCH', 'Sick day',                           '2020-01-01'),
    ('CARE_DAY',          'SLS_0520', 'OK24', 'AC_RESEARCH', 'Care day (omsorgsdage)',             '2020-01-01'),
    ('CHILD_SICK_DAY',    'SLS_0530', 'OK24', 'AC_RESEARCH', 'Childs 1st sick day',                '2020-01-01'),
    ('CHILD_SICK_DAY_2',  'SLS_0531', 'OK24', 'AC_RESEARCH', 'Childs 2nd sick day',                '2020-01-01'),
    ('CHILD_SICK_DAY_3',  'SLS_0532', 'OK24', 'AC_RESEARCH', 'Childs 3rd sick day',                '2020-01-01'),
    ('SENIOR_DAY',        'SLS_0550', 'OK24', 'AC_RESEARCH', 'Senior day',                         '2020-01-01'),
    ('LEAVE_WITH_PAY',    'SLS_0565', 'OK24', 'AC_RESEARCH', 'Leave with pay',                     '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK24', 'AC_RESEARCH', 'Leave without pay',                  '2020-01-01'),
    ('TRAVEL_WORK',       'SLS_0820', 'OK24', 'AC_RESEARCH', 'Travel time (working)',              '2020-01-01'),
    ('TRAVEL_NON_WORK',   'SLS_0830', 'OK24', 'AC_RESEARCH', 'Travel time (non-working)',          '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK24', 'AC_RESEARCH', 'Parental leave', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK24', 'AC_RESEARCH', 'Special holiday allowance', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK24', 'AC_RESEARCH', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK24', 'AC_RESEARCH', 'On-call duty compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK24', 'AC_RESEARCH', 'Call-in work compensation', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- AC_RESEARCH OK26
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('NORMAL_HOURS',      'SLS_0110', 'OK26', 'AC_RESEARCH', 'Normal hours',                       '2020-01-01'),
    ('MERARBEJDE',        'SLS_0310', 'OK26', 'AC_RESEARCH', 'Merarbejde (extra work)',            '2020-01-01'),
    ('VACATION',          'SLS_0510', 'OK26', 'AC_RESEARCH', 'Vacation',                           '2020-01-01'),
    ('SICK_DAY',          'SLS_0540', 'OK26', 'AC_RESEARCH', 'Sick day',                           '2020-01-01'),
    ('CARE_DAY',          'SLS_0520', 'OK26', 'AC_RESEARCH', 'Care day (omsorgsdage)',             '2020-01-01'),
    ('CHILD_SICK_DAY',    'SLS_0530', 'OK26', 'AC_RESEARCH', 'Childs 1st sick day',                '2020-01-01'),
    -- shortcut(QUAL-249): the call-home day is exported under the child's first sick day's code SLS_0530, provisional; upgrade when the Phase B payroll experts name its wage type (R-16)
    ('CHILD_SICK_CALL_HOME', 'SLS_0530', 'OK26', 'AC_RESEARCH', 'Childs sick day, call-home hours', '2020-01-01'),
    ('CHILD_SICK_DAY_2',  'SLS_0531', 'OK26', 'AC_RESEARCH', 'Childs 2nd sick day',                '2020-01-01'),
    ('CHILD_SICK_DAY_3',  'SLS_0532', 'OK26', 'AC_RESEARCH', 'Childs 3rd sick day',                '2020-01-01'),
    ('SENIOR_DAY',        'SLS_0550', 'OK26', 'AC_RESEARCH', 'Senior day',                         '2020-01-01'),
    ('LEAVE_WITH_PAY',    'SLS_0565', 'OK26', 'AC_RESEARCH', 'Leave with pay',                     '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK26', 'AC_RESEARCH', 'Leave without pay',                  '2020-01-01'),
    ('TRAVEL_WORK',       'SLS_0820', 'OK26', 'AC_RESEARCH', 'Travel time (working)',              '2020-01-01'),
    ('TRAVEL_NON_WORK',   'SLS_0830', 'OK26', 'AC_RESEARCH', 'Travel time (non-working)',          '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK26', 'AC_RESEARCH', 'Parental leave', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK26', 'AC_RESEARCH', 'Special holiday allowance', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK26', 'AC_RESEARCH', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK26', 'AC_RESEARCH', 'On-call duty compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK26', 'AC_RESEARCH', 'Call-in work compensation', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- AC_TEACHING OK24
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('NORMAL_HOURS',      'SLS_0110', 'OK24', 'AC_TEACHING', 'Normal hours',                       '2020-01-01'),
    ('MERARBEJDE',        'SLS_0310', 'OK24', 'AC_TEACHING', 'Merarbejde (extra work)',            '2020-01-01'),
    ('VACATION',          'SLS_0510', 'OK24', 'AC_TEACHING', 'Vacation',                           '2020-01-01'),
    ('SICK_DAY',          'SLS_0540', 'OK24', 'AC_TEACHING', 'Sick day',                           '2020-01-01'),
    ('CARE_DAY',          'SLS_0520', 'OK24', 'AC_TEACHING', 'Care day (omsorgsdage)',             '2020-01-01'),
    ('CHILD_SICK_DAY',    'SLS_0530', 'OK24', 'AC_TEACHING', 'Childs 1st sick day',                '2020-01-01'),
    ('CHILD_SICK_DAY_2',  'SLS_0531', 'OK24', 'AC_TEACHING', 'Childs 2nd sick day',                '2020-01-01'),
    ('CHILD_SICK_DAY_3',  'SLS_0532', 'OK24', 'AC_TEACHING', 'Childs 3rd sick day',                '2020-01-01'),
    ('SENIOR_DAY',        'SLS_0550', 'OK24', 'AC_TEACHING', 'Senior day',                         '2020-01-01'),
    ('LEAVE_WITH_PAY',    'SLS_0565', 'OK24', 'AC_TEACHING', 'Leave with pay',                     '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK24', 'AC_TEACHING', 'Leave without pay',                  '2020-01-01'),
    ('TRAVEL_WORK',       'SLS_0820', 'OK24', 'AC_TEACHING', 'Travel time (working)',              '2020-01-01'),
    ('TRAVEL_NON_WORK',   'SLS_0830', 'OK24', 'AC_TEACHING', 'Travel time (non-working)',          '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK24', 'AC_TEACHING', 'Parental leave', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK24', 'AC_TEACHING', 'Special holiday allowance', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK24', 'AC_TEACHING', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK24', 'AC_TEACHING', 'On-call duty compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK24', 'AC_TEACHING', 'Call-in work compensation', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- AC_TEACHING OK26
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('NORMAL_HOURS',      'SLS_0110', 'OK26', 'AC_TEACHING', 'Normal hours',                       '2020-01-01'),
    ('MERARBEJDE',        'SLS_0310', 'OK26', 'AC_TEACHING', 'Merarbejde (extra work)',            '2020-01-01'),
    ('VACATION',          'SLS_0510', 'OK26', 'AC_TEACHING', 'Vacation',                           '2020-01-01'),
    ('SICK_DAY',          'SLS_0540', 'OK26', 'AC_TEACHING', 'Sick day',                           '2020-01-01'),
    ('CARE_DAY',          'SLS_0520', 'OK26', 'AC_TEACHING', 'Care day (omsorgsdage)',             '2020-01-01'),
    ('CHILD_SICK_DAY',    'SLS_0530', 'OK26', 'AC_TEACHING', 'Childs 1st sick day',                '2020-01-01'),
    -- shortcut(QUAL-249): the call-home day is exported under the child's first sick day's code SLS_0530, provisional; upgrade when the Phase B payroll experts name its wage type (R-16)
    ('CHILD_SICK_CALL_HOME', 'SLS_0530', 'OK26', 'AC_TEACHING', 'Childs sick day, call-home hours', '2020-01-01'),
    ('CHILD_SICK_DAY_2',  'SLS_0531', 'OK26', 'AC_TEACHING', 'Childs 2nd sick day',                '2020-01-01'),
    ('CHILD_SICK_DAY_3',  'SLS_0532', 'OK26', 'AC_TEACHING', 'Childs 3rd sick day',                '2020-01-01'),
    ('SENIOR_DAY',        'SLS_0550', 'OK26', 'AC_TEACHING', 'Senior day',                         '2020-01-01'),
    ('LEAVE_WITH_PAY',    'SLS_0565', 'OK26', 'AC_TEACHING', 'Leave with pay',                     '2020-01-01'),
    ('LEAVE_WITHOUT_PAY', 'SLS_0560', 'OK26', 'AC_TEACHING', 'Leave without pay',                  '2020-01-01'),
    ('TRAVEL_WORK',       'SLS_0820', 'OK26', 'AC_TEACHING', 'Travel time (working)',              '2020-01-01'),
    ('TRAVEL_NON_WORK',   'SLS_0830', 'OK26', 'AC_TEACHING', 'Travel time (non-working)',          '2020-01-01'),
    ('PARENTAL_LEAVE', 'SLS_0540', 'OK26', 'AC_TEACHING', 'Parental leave', '2020-01-01'),
    ('SPECIAL_HOLIDAY_ALLOWANCE', 'SLS_0570', 'OK26', 'AC_TEACHING', 'Special holiday allowance', '2020-01-01'),
    ('FLEX_PAYOUT', 'SLS_0610', 'OK26', 'AC_TEACHING', 'Flex above plus cap paid 1:1 (PAY_1_1 only)', '2020-01-01'),
    ('ON_CALL_DUTY', 'SLS_0710', 'OK26', 'AC_TEACHING', 'On-call duty compensation', '2020-01-01'),
    ('CALL_IN_WORK', 'SLS_0810', 'OK26', 'AC_TEACHING', 'Call-in work compensation', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- ============================================================
-- SPRINT 12: Agreement Configuration Management (ADR-014)
-- ============================================================

-- Agreement configs table — single source of truth for all agreement rule configs
CREATE TABLE IF NOT EXISTS agreement_configs (
    config_id               UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    agreement_code          TEXT        NOT NULL,
    ok_version              TEXT        NOT NULL,
    status                  TEXT        NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT', 'ACTIVE', 'ARCHIVED')),
    -- Norm & Flex
    weekly_norm_hours       DECIMAL     NOT NULL,
    norm_model              TEXT        NOT NULL DEFAULT 'WEEKLY_HOURS',
    annual_norm_hours       DECIMAL     NOT NULL DEFAULT 1924,
    -- Overtime
    has_overtime            BOOLEAN     NOT NULL,
    has_merarbejde          BOOLEAN     NOT NULL,
    -- Supplements
    evening_supplement_enabled  BOOLEAN NOT NULL DEFAULT FALSE,
    night_supplement_enabled    BOOLEAN NOT NULL DEFAULT FALSE,
    weekend_supplement_enabled  BOOLEAN NOT NULL DEFAULT FALSE,
    holiday_supplement_enabled  BOOLEAN NOT NULL DEFAULT FALSE,
    evening_start           INT         NOT NULL DEFAULT 17,
    evening_end             INT         NOT NULL DEFAULT 23,
    night_start             INT         NOT NULL DEFAULT 23,
    night_end               INT         NOT NULL DEFAULT 6,
    evening_rate            DECIMAL     NOT NULL DEFAULT 1.25,
    night_rate              DECIMAL     NOT NULL DEFAULT 1.50,
    weekend_saturday_rate   DECIMAL     NOT NULL DEFAULT 1.50,
    weekend_sunday_rate     DECIMAL     NOT NULL DEFAULT 2.0,
    holiday_rate            DECIMAL     NOT NULL DEFAULT 2.0,
    -- On-call
    on_call_duty_enabled    BOOLEAN     NOT NULL DEFAULT FALSE,
    on_call_duty_rate       DECIMAL     NOT NULL DEFAULT 0.33,
    call_in_work_enabled    BOOLEAN     NOT NULL DEFAULT FALSE,
    call_in_minimum_hours   DECIMAL     NOT NULL DEFAULT 3.0,
    call_in_rate            DECIMAL     NOT NULL DEFAULT 1.0,
    -- Travel
    travel_time_enabled     BOOLEAN     NOT NULL DEFAULT FALSE,
    working_travel_rate     DECIMAL     NOT NULL DEFAULT 1.0,
    non_working_travel_rate DECIMAL     NOT NULL DEFAULT 0.5,
    -- Working time compliance (Sprint 16)
    max_daily_hours                 DECIMAL     NOT NULL DEFAULT 13.0,
    minimum_rest_hours              DECIMAL     NOT NULL DEFAULT 11.0,
    rest_period_derogation_allowed  BOOLEAN     NOT NULL DEFAULT FALSE,
    weekly_max_hours_reference_period INT       NOT NULL DEFAULT 17,
    voluntary_unsocial_hours_allowed BOOLEAN    NOT NULL DEFAULT TRUE,
    -- Overtime governance & compensation (Sprint 17)
    default_compensation_model      TEXT        NOT NULL DEFAULT 'AFSPADSERING',
    employee_compensation_choice    BOOLEAN     NOT NULL DEFAULT FALSE,
    max_overtime_hours_per_period    DECIMAL     NOT NULL DEFAULT 0,
    overtime_requires_pre_approval  BOOLEAN     NOT NULL DEFAULT FALSE,
    -- Metadata
    created_by              TEXT        NOT NULL DEFAULT 'SYSTEM_SEED',
    created_at              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    published_at            TIMESTAMPTZ,
    archived_at             TIMESTAMPTZ,
    -- The day from which this config applies (ADR-014, ADR-043 D12). Mandatory and deliberately
    -- WITHOUT a DEFAULT: a writer that forgets the date must fail at insert, never silently mean
    -- "in force since always". The seeds below write '0001-01-01' (the history-covering anchor).
    applies_from            DATE        NOT NULL,
    cloned_from_id          UUID        REFERENCES agreement_configs(config_id),
    description             TEXT,
    -- S122 / TASK-12200 (P6 compensation-vocabulary authority gap) construction-enforcement:
    -- the base CREATE bakes the CHECK for greenfield DBs; the guarded DROP/ADD ALTER below lands
    -- the SAME named constraint on legacy DBs (CREATE TABLE IF NOT EXISTS is a no-op there) —
    -- the exact idiom of entitlement_configs_full_day_only_types.
    CONSTRAINT agreement_configs_default_compensation_model_check
        CHECK (default_compensation_model IN ('AFSPADSERING', 'UDBETALING'))
);

-- Only one ACTIVE per (agreement_code, ok_version)
CREATE UNIQUE INDEX IF NOT EXISTS idx_agreement_configs_active
    ON agreement_configs (agreement_code, ok_version) WHERE status = 'ACTIVE';

CREATE INDEX IF NOT EXISTS idx_agreement_configs_code_version
    ON agreement_configs (agreement_code, ok_version);
CREATE INDEX IF NOT EXISTS idx_agreement_configs_status
    ON agreement_configs (status);

-- S122 / TASK-12200 (P6 compensation-vocabulary authority gap): the standing-preference
-- compensation model is a closed system vocabulary (AFSPADSERING | UDBETALING). Guarded named
-- CHECK in the init.sql house form (DROP-then-ADD) so it reaches legacy/rerun DBs where the
-- inline column predates the constraint — same idiom as entitlement_configs_full_day_only_types.
-- The guarded SET DEFAULT corrects the S17 inversion trap on a LEGACY/rerun DB too: the inline
-- CREATE-TABLE DEFAULT only lands greenfield (the CREATE is skipped when the table exists), so
-- an existing DB would otherwise keep DEFAULT 'UDBETALING' — the Step-7a Codex BLOCKER.
ALTER TABLE agreement_configs
ALTER COLUMN default_compensation_model SET DEFAULT 'AFSPADSERING';

ALTER TABLE agreement_configs
DROP CONSTRAINT IF EXISTS agreement_configs_default_compensation_model_check;

ALTER TABLE agreement_configs
ADD CONSTRAINT agreement_configs_default_compensation_model_check
CHECK (default_compensation_model IN ('AFSPADSERING', 'UDBETALING'));

-- Agreement config audit trail (append-only)
CREATE TABLE IF NOT EXISTS agreement_config_audit (
    audit_id        BIGSERIAL   PRIMARY KEY,
    config_id       UUID        NOT NULL,
    action          TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'PUBLISHED', 'ARCHIVED', 'CLONED')),
    previous_data   JSONB,
    new_data        JSONB,
    actor_id        TEXT        NOT NULL,
    actor_role      TEXT        NOT NULL,
    timestamp       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_agreement_config_audit_config
    ON agreement_config_audit(config_id);

-- Compensatory rest tracking (Sprint 16: Working Time Compliance)
CREATE TABLE IF NOT EXISTS compensatory_rest (
    id                  UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL,
    source_date         DATE        NOT NULL,
    compensatory_date   DATE,
    hours               DECIMAL     NOT NULL,
    status              TEXT        NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING', 'GRANTED', 'EXPIRED')),
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_compensatory_rest_employee
    ON compensatory_rest(employee_id);
CREATE INDEX IF NOT EXISTS idx_compensatory_rest_status
    ON compensatory_rest(status);

-- Seed 10 agreement configs from CentralAgreementConfigs (status=ACTIVE)
-- AC OK24
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('AC', 'OK24', 'ACTIVE', 37.0, 'WEEKLY_HOURS', 1924, FALSE, TRUE, FALSE, FALSE, FALSE, FALSE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, FALSE, 0.33, FALSE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, FALSE, 17, TRUE, 'AFSPADSERING', FALSE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'AC OK24 — Standard akademiker agreement')
ON CONFLICT DO NOTHING;

-- AC OK26
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('AC', 'OK26', 'ACTIVE', 37.0, 'WEEKLY_HOURS', 1924, FALSE, TRUE, FALSE, FALSE, FALSE, FALSE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, FALSE, 0.33, FALSE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, FALSE, 17, TRUE, 'AFSPADSERING', FALSE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'AC OK26 — Standard akademiker agreement')
ON CONFLICT DO NOTHING;

-- HK OK24
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('HK', 'OK24', 'ACTIVE', 37.0, 'WEEKLY_HOURS', 1924, TRUE, FALSE, TRUE, TRUE, TRUE, TRUE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, TRUE, 0.33, TRUE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, TRUE, 17, TRUE, 'AFSPADSERING', TRUE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'HK OK24 — Handels- og kontorfunktionærer')
ON CONFLICT DO NOTHING;

-- HK OK26
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('HK', 'OK26', 'ACTIVE', 37.0, 'WEEKLY_HOURS', 1924, TRUE, FALSE, TRUE, TRUE, TRUE, TRUE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, TRUE, 0.33, TRUE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, TRUE, 17, TRUE, 'AFSPADSERING', TRUE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'HK OK26 — Handels- og kontorfunktionærer')
ON CONFLICT DO NOTHING;

-- PROSA OK24
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('PROSA', 'OK24', 'ACTIVE', 37.0, 'WEEKLY_HOURS', 1924, TRUE, FALSE, TRUE, TRUE, TRUE, TRUE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, TRUE, 0.33, TRUE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, TRUE, 17, TRUE, 'AFSPADSERING', TRUE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'PROSA OK24 — IT-faglig organisation')
ON CONFLICT DO NOTHING;

-- PROSA OK26
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('PROSA', 'OK26', 'ACTIVE', 37.0, 'WEEKLY_HOURS', 1924, TRUE, FALSE, TRUE, TRUE, TRUE, TRUE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, TRUE, 0.33, TRUE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, TRUE, 17, TRUE, 'AFSPADSERING', TRUE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'PROSA OK26 — IT-faglig organisation')
ON CONFLICT DO NOTHING;

-- AC_RESEARCH OK24
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('AC_RESEARCH', 'OK24', 'ACTIVE', 37.0, 'ANNUAL_ACTIVITY', 1924, FALSE, TRUE, FALSE, FALSE, FALSE, FALSE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, FALSE, 0.33, FALSE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, FALSE, 17, TRUE, 'AFSPADSERING', FALSE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'AC_RESEARCH OK24 — Researchers (annual norm 1924h)')
ON CONFLICT DO NOTHING;

-- AC_RESEARCH OK26
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('AC_RESEARCH', 'OK26', 'ACTIVE', 37.0, 'ANNUAL_ACTIVITY', 1924, FALSE, TRUE, FALSE, FALSE, FALSE, FALSE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, FALSE, 0.33, FALSE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, FALSE, 17, TRUE, 'AFSPADSERING', FALSE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'AC_RESEARCH OK26 — Researchers (annual norm 1924h)')
ON CONFLICT DO NOTHING;

-- AC_TEACHING OK24
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('AC_TEACHING', 'OK24', 'ACTIVE', 37.0, 'ANNUAL_ACTIVITY', 1680, FALSE, TRUE, FALSE, FALSE, FALSE, FALSE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, FALSE, 0.33, FALSE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, FALSE, 17, TRUE, 'AFSPADSERING', FALSE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'AC_TEACHING OK24 — Teaching staff (1680h annual norm)')
ON CONFLICT DO NOTHING;

-- AC_TEACHING OK26
INSERT INTO agreement_configs (agreement_code, ok_version, status, weekly_norm_hours, norm_model, annual_norm_hours, has_overtime, has_merarbejde, evening_supplement_enabled, night_supplement_enabled, weekend_supplement_enabled, holiday_supplement_enabled, evening_start, evening_end, night_start, night_end, evening_rate, night_rate, weekend_saturday_rate, weekend_sunday_rate, holiday_rate, on_call_duty_enabled, on_call_duty_rate, call_in_work_enabled, call_in_minimum_hours, call_in_rate, travel_time_enabled, working_travel_rate, non_working_travel_rate, max_daily_hours, minimum_rest_hours, rest_period_derogation_allowed, weekly_max_hours_reference_period, voluntary_unsocial_hours_allowed, default_compensation_model, employee_compensation_choice, max_overtime_hours_per_period, overtime_requires_pre_approval, created_by, published_at, applies_from, description)
VALUES
('AC_TEACHING', 'OK26', 'ACTIVE', 37.0, 'ANNUAL_ACTIVITY', 1680, FALSE, TRUE, FALSE, FALSE, FALSE, FALSE, 17, 23, 23, 6, 1.25, 1.50, 1.50, 2.0, 2.0, FALSE, 0.33, FALSE, 3.0, 1.0, TRUE, 1.0, 0.5, 13.0, 11.0, FALSE, 17, TRUE, 'AFSPADSERING', FALSE, 0, FALSE, 'SYSTEM_SEED', NOW(), '0001-01-01', 'AC_TEACHING OK26 — Teaching staff (1680h annual norm)')
ON CONFLICT DO NOTHING;

-- ============================================================
-- SPRINT 11 SEED DATA: NORM_DEVIATION wage type
-- ============================================================

-- NORM_DEVIATION wage type mappings (merarbejde from norm surplus, AC agreements only)
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('NORM_DEVIATION', 'SLS_0150', 'OK24', 'AC', 'Norm deviation (merarbejde from norm surplus)', '2020-01-01'),
    ('NORM_DEVIATION', 'SLS_0150', 'OK24', 'AC_RESEARCH', 'Norm deviation (merarbejde from norm surplus)', '2020-01-01'),
    ('NORM_DEVIATION', 'SLS_0150', 'OK24', 'AC_TEACHING', 'Norm deviation (merarbejde from norm surplus)', '2020-01-01'),
    ('NORM_DEVIATION', 'SLS_0150', 'OK26', 'AC', 'Norm deviation (merarbejde from norm surplus)', '2020-01-01'),
    ('NORM_DEVIATION', 'SLS_0150', 'OK26', 'AC_RESEARCH', 'Norm deviation (merarbejde from norm surplus)', '2020-01-01'),
    ('NORM_DEVIATION', 'SLS_0150', 'OK26', 'AC_TEACHING', 'Norm deviation (merarbejde from norm surplus)', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- ============================================================
-- SPRINT 14: Position Override Configs + Audit Tables
-- ============================================================

CREATE TABLE IF NOT EXISTS position_override_configs (
    override_id         UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    agreement_code      TEXT        NOT NULL,
    ok_version          TEXT        NOT NULL,
    position_code       TEXT        NOT NULL REFERENCES positions(position_code),
    status              TEXT        NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE', 'INACTIVE')),
    weekly_norm_hours   DECIMAL,
    -- The date of this head row's current state (ADR-043 D12); the dated history is
    -- position_override_config_versions. Mandatory, no DEFAULT: a writer that forgets the date
    -- must fail at insert, never silently mean "in force since always".
    applies_from        DATE        NOT NULL,
    created_by          TEXT        NOT NULL DEFAULT 'SYSTEM_SEED',
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    description         TEXT
);

-- Only one ACTIVE override per (agreement_code, ok_version, position_code)
CREATE UNIQUE INDEX IF NOT EXISTS idx_position_override_active_unique
    ON position_override_configs (agreement_code, ok_version, position_code)
    WHERE status = 'ACTIVE';

CREATE TABLE IF NOT EXISTS position_override_config_audit (
    audit_id        BIGSERIAL   PRIMARY KEY,
    override_id     UUID        NOT NULL,
    action          TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'ACTIVATED', 'DEACTIVATED')),
    previous_data   JSONB,
    new_data        JSONB,
    actor_id        TEXT        NOT NULL,
    actor_role      TEXT        NOT NULL,
    timestamp       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- The override's dated version history (NR-P8, ADR-043 D12). APPEND-ONLY: writers only insert;
-- nothing updates or deletes a row. position_override_configs stays the editable head row and keeps
-- its id, ETag and audit trail. The in-force read takes the newest version on or before the day
-- (greatest applies_from, then greatest recorded_at). recorded_at comes from the clock at insert,
-- never from a writer (NR-P16). applies_from has no DEFAULT: a writer that forgets it fails at insert.
CREATE TABLE IF NOT EXISTS position_override_config_versions (
    version_id          BIGSERIAL   PRIMARY KEY,
    override_id         UUID        NOT NULL REFERENCES position_override_configs(override_id),
    applies_from        DATE        NOT NULL,
    state               TEXT        NOT NULL CHECK (state IN ('ACTIVE', 'INACTIVE')),
    weekly_norm_hours   DECIMAL,
    recorded_at         TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
    recorded_by         TEXT        NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_position_override_config_versions_read
    ON position_override_config_versions (override_id, applies_from, recorded_at);

CREATE TABLE IF NOT EXISTS wage_type_mapping_audit (
    audit_id        BIGSERIAL   PRIMARY KEY,
    time_type       TEXT        NOT NULL,
    ok_version      TEXT        NOT NULL,
    agreement_code  TEXT        NOT NULL,
    position        TEXT        NOT NULL DEFAULT '',
    -- S29: SUPERSEDED added inline for greenfield (migration block widens legacy DBs to match).
    action          TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED')),
    previous_data   JSONB,
    new_data        JSONB,
    actor_id        TEXT        NOT NULL,
    actor_role      TEXT        NOT NULL,
    timestamp       TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- ============================================================
-- SPRINT 15: Entitlement Management Tables
-- ============================================================

-- S30 / ADR-021: effective-dating columns + partial-unique-index pattern baked
-- into the schema so greenfield bootstrap is single-pass. The migration block
-- further down in this file remains idempotent on top of this shape (each
-- ALTER is guarded by IF NOT EXISTS / DROP CONSTRAINT IF EXISTS) and is the
-- path for legacy environments still on the pre-S30 single-row schema.
-- `version` column is added by the S25 / ADR-019 migration block below.
CREATE TABLE IF NOT EXISTS entitlement_configs (
    config_id               UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    entitlement_type        TEXT        NOT NULL,
    agreement_code          TEXT        NOT NULL,
    ok_version              TEXT        NOT NULL,
    annual_quota            DECIMAL     NOT NULL,
    accrual_model           TEXT        NOT NULL DEFAULT 'IMMEDIATE',
    reset_month             INT         NOT NULL DEFAULT 1,
    carryover_max           DECIMAL     NOT NULL DEFAULT 0,
    pro_rate_by_part_time   BOOLEAN     NOT NULL DEFAULT true,
    is_per_episode          BOOLEAN     NOT NULL DEFAULT false,
    min_age                 INT,
    description             TEXT,
    created_at              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    effective_from          DATE        NOT NULL DEFAULT '0001-01-01',
    effective_to            DATE,
    -- S73 / TASK-7301 (SPRINT-73 R2, owner ruling D-A 2026-06-13): full-day-only day-shape flag.
    -- TRUE ⇒ a registration of this entitlement type must equal the day's ADR-032 consumption
    -- basis EXACTLY (the Skema save guard enforces it). Config-driven so the rule is versioned
    -- and evented like every other entitlement-policy field. Greenfield CARE_DAY/SENIOR_DAY
    -- seeds below carry TRUE inline; legacy DBs gain the column + backfill via the guarded
    -- 's73-full-day-only-schema' segment at the end of this file.
    full_day_only           BOOLEAN     NOT NULL DEFAULT FALSE,
    -- S68 Step-7a Codex c2 (B1 soundness) — the Danish vacation year is STATUTORILY fixed at
    -- 1 Sep – 31 Aug (samtidighedsferie, LBK 152/2024 § 4); the entire §21/§24 settlement boundary
    -- (31 Dec of the ferieår-end year) is built on reset_month = 9 for VACATION. A VACATION config
    -- with any other reset_month is legally malformed and would let the settlement poller (which
    -- reads the live config) diverge from the dated-snapshot valuation. Pin it at the data layer so
    -- the "uniform 9" invariant holds for every fresh-DB write path (endpoint, seeder, direct SQL);
    -- the legacy-DB upgrade path lands the same CHECK via the schema_migrations-guarded ALTER block
    -- 's68-vacation-reset-month-check' below (CREATE TABLE IF NOT EXISTS is a no-op on a legacy DB).
    -- Other types (CARE_DAY/SENIOR_DAY = calendar-year reset_month 1) are unconstrained.
    CONSTRAINT entitlement_configs_vacation_reset_month CHECK (
        entitlement_type <> 'VACATION' OR reset_month = 9
    ),
    -- S73 / TASK-7301 (SPRINT-73 R2 construction-enforcement, the S68-B1 lesson): the D-A
    -- owner ruling "CARE_DAY + SENIOR_DAY are FULL-DAY-ONLY" is a PRODUCT RULE, not a default —
    -- an admin config write (endpoint, seeder, direct SQL) must not be able to silently
    -- un-rule it. The base CREATE bakes the CHECK for greenfield DBs; the legacy path lands
    -- the SAME named constraint via the 's73-full-day-only-schema' DO-block (CREATE TABLE IF
    -- NOT EXISTS is a no-op on a legacy DB). Flipping this later is a deliberate schema/owner
    -- change, mirroring the S68 VACATION reset_month enforcement above.
    CONSTRAINT entitlement_configs_full_day_only_types CHECK (
        entitlement_type NOT IN ('CARE_DAY', 'SENIOR_DAY') OR full_day_only
    )
);

-- ADR-021 D2: at most one open row per natural key (S21 D2.1 partial-unique pattern).
CREATE UNIQUE INDEX IF NOT EXISTS idx_ec_natural_key_open
    ON entitlement_configs (entitlement_type, agreement_code, ok_version)
    WHERE effective_to IS NULL;

-- ADR-021 D3 conflict target: forbids duplicate history rows on (natural_key, effective_from).
CREATE UNIQUE INDEX IF NOT EXISTS idx_ec_natural_key_history
    ON entitlement_configs (entitlement_type, agreement_code, ok_version, effective_from);

-- ADR-021: audit table for entitlement_configs admin CRUD. Mirrors
-- wage_type_mapping_audit (singular) post-S25 migration shape — version_before
-- + version_after baked directly into the base CREATE (NOT a separate S25-style
-- ALTER) because this table is brand-new in S30. action CHECK includes
-- SUPERSEDED inline (S29 wage_type_mapping_audit precedent). No FK on
-- config_id because supersession + soft-delete create FK-invalidating histories.
CREATE TABLE IF NOT EXISTS entitlement_config_audit (
    audit_id            BIGSERIAL   PRIMARY KEY,
    config_id           UUID        NOT NULL,
    entitlement_type    TEXT        NOT NULL,
    agreement_code      TEXT        NOT NULL,
    ok_version          TEXT        NOT NULL,
    action              TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED')),
    previous_data       JSONB,
    new_data            JSONB,
    version_before      BIGINT      NULL,
    version_after       BIGINT      NULL,
    actor_id            TEXT        NOT NULL,
    actor_role          TEXT        NOT NULL,
    timestamp           TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS entitlement_balances (
    balance_id              UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id             TEXT        NOT NULL,
    entitlement_type        TEXT        NOT NULL,
    entitlement_year        INT         NOT NULL,
    total_quota             DECIMAL     NOT NULL,
    used                    DECIMAL     NOT NULL DEFAULT 0,
    planned                 DECIMAL     NOT NULL DEFAULT 0,
    carryover_in            DECIMAL     NOT NULL DEFAULT 0,
    -- Settled year only: Σ current booking rows' stored days − frozen used; set, never incremented; 0 in an open year.
    pending_used_delta      DECIMAL     NOT NULL DEFAULT 0,
    updated_at              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (employee_id, entitlement_type, entitlement_year)
);

-- =========================================================================
-- S73 / TASK-7301 (SPRINT-73 R2, owner ruling D-A 2026-06-13) — the FULL-DAY-ONLY
--   day-shape flag on entitlement_configs (CARE_DAY + SENIOR_DAY are whole days,
--   "hele dage"; CHILD_SICK stays hours-based).
--
-- PLACEMENT (deliberate — differs from the at-EOF S68/S72 precedents): this guarded
-- segment sits BEFORE the seed INSERT below because the seed now references the new
-- full_day_only column inline (the R2 ordering pin: the CHECK must never reject
-- init.sql's own seeds). On a LEGACY DB the base CREATE TABLE IF NOT EXISTS is a
-- no-op, so without this block the seed INSERT would 42703 on the missing column —
-- the column must land first in file order.
--
-- 3-path idempotent (the s68-vacation-reset-month-check shape):
--   • greenfield first apply — the ALTER no-ops against the inline column, the
--     backfill touches zero rows (the seeds have not been inserted yet; they carry
--     TRUE inline below), and the DROP-then-ADD re-lands the same named CHECK the
--     base CREATE already baked;
--   • legacy first apply — the column lands, the type-keyed backfill flips every
--     existing CARE_DAY/SENIOR_DAY row (ALL agreement/OK pairs) to TRUE, and ONLY
--     THEN is the constraint added (remediate-then-constrain, the S68 precedent —
--     the R2 ordering pin: backfill UPDATE BEFORE ADD CONSTRAINT);
--   • any re-apply — the schema_migrations ledger short-circuits.
--
-- The S73-FULL-DAY-ONLY-SEGMENT markers are extracted VERBATIM by
-- FullDayOnlyMigrationTests (the S71/S72 harness pattern: the test runs this exact
-- segment against a reconstructed pre-S73 schema, twice) — keep the marker lines
-- intact and keep all S73 DDL between them.
-- =========================================================================
-- S73-FULL-DAY-ONLY-SEGMENT-BEGIN
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s73-full-day-only-schema', 'SPRINT-73 R2 / owner ruling D-A: entitlement_configs.full_day_only BOOLEAN NOT NULL DEFAULT FALSE + type-keyed backfill (CARE_DAY + SENIOR_DAY -> TRUE, all agreement/OK pairs) + the entitlement_configs_full_day_only_types construction-enforcement CHECK (remediate-then-constrain).')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Legacy path: the inline column on the base CREATE cannot reach a pre-S73 DB.
    ALTER TABLE entitlement_configs
    ADD COLUMN IF NOT EXISTS full_day_only BOOLEAN NOT NULL DEFAULT FALSE;

    -- Backfill BEFORE the constraint (R2 ordering pin): type-keyed across ALL
    -- agreement/OK pairs — history rows included, so dated reads at any asOf
    -- resolve the D-A rule consistently.
    UPDATE entitlement_configs
    SET full_day_only = TRUE
    WHERE entitlement_type IN ('CARE_DAY', 'SENIOR_DAY')
      AND NOT full_day_only;

    -- Construction-enforcement (R2, the S68-B1 uniform-by-construction lesson):
    -- DROP-then-ADD covers both greenfield (where the base CREATE already baked
    -- the CHECK) and legacy (where it cannot exist yet).
    ALTER TABLE entitlement_configs
    DROP CONSTRAINT IF EXISTS entitlement_configs_full_day_only_types;

    ALTER TABLE entitlement_configs
    ADD CONSTRAINT entitlement_configs_full_day_only_types
    CHECK (entitlement_type NOT IN ('CARE_DAY', 'SENIOR_DAY') OR full_day_only);
END
$$;
-- S73-FULL-DAY-ONLY-SEGMENT-END

-- Seed entitlement configs: AC/HK/PROSA × OK24/OK26 × 5 types = 30 rows
-- S30 TASK-3006 (ADR-021 D3): seed-INSERT rewrite to include effective_from
-- + ON CONFLICT on (natural_key, effective_from) targeting idx_ec_natural_key_history
-- so the block is idempotent across `docker compose down -v && up` re-runs (S29
-- TASK-2906 / ADR-020 D3 precedent on wage_type_mappings at init.sql:1335,1353).
-- Anchor '0001-01-01' matches the base CREATE TABLE default at L1129 — sentinel
-- "pre-launch" effective_from, NOT a real agreement-start date.
-- S73 / TASK-7301 (R2 ordering pin, Step-0b c2): the seed INSERTs carry full_day_only INLINE —
-- the entitlement_configs_full_day_only_types CHECK must never reject init.sql's own seeds.
-- CARE_DAY + SENIOR_DAY rows (ALL agreement/OK pairs, AC variants included) carry TRUE per the
-- D-A owner ruling; every other type carries FALSE (CHILD_SICK stays hours-based).
INSERT INTO entitlement_configs (entitlement_type, agreement_code, ok_version, annual_quota, accrual_model, reset_month, carryover_max, pro_rate_by_part_time, is_per_episode, min_age, description, effective_from, full_day_only) VALUES
    -- VACATION: 25 days, reset September, carryover 5
    -- S60 / ADR-030: accrual_model = MONTHLY_ACCRUAL (samtidighedsferie: 2,08 a whole month, 0,07 a day in a part month).
    -- Sentinel reseed (NOT supersession) — preserves ADR-021 D5 invariant (no new effective_from row).
    -- S63 / ADR-031: pro_rate_by_part_time = false — flat day-count per Ferieloven §5 (sentinel reseed, NOT supersession — preserves ADR-021 D5 invariant)
    ('VACATION', 'AC', 'OK24', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage', '0001-01-01', false),
    ('VACATION', 'AC', 'OK26', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage', '0001-01-01', false),
    ('VACATION', 'HK', 'OK24', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage', '0001-01-01', false),
    ('VACATION', 'HK', 'OK26', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage', '0001-01-01', false),
    ('VACATION', 'PROSA', 'OK24', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage', '0001-01-01', false),
    ('VACATION', 'PROSA', 'OK26', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage', '0001-01-01', false),
    -- SPECIAL_HOLIDAY: 5 days, CALENDAR-year accrual (reset January), no carryover
    -- S60 / ADR-030: MONTHLY_ACCRUAL (0,42 a whole month, a part month by its share of days); no forskud (ferieaftale §13 stk.4) enforced in rule engine.
    -- S63 / ADR-031: pro_rate_by_part_time = false — flat day-count per Ferieloven §5 (sentinel reseed, NOT supersession — preserves ADR-021 D5 invariant)
    -- S80 / TASK-8001 (ADR-033 Slice 2, R1 — D11 model correction): reset_month 9 → 1. Særlige
    -- feriedage accrue on the CALENDAR year (1 Jan–31 Dec, Cirkulære 021-24 §12), NOT the Sep–Aug
    -- ferieår. The §12 stk.2 taking window (1 May Y+1–30 Apr Y+2) + 30-Apr-(Y+2) settlement boundary
    -- are layered by the shared EntitlementPeriodResolver (not expressible by raw reset_month). The
    -- VACATION-only reset_month CHECK above does NOT constrain SPECIAL_HOLIDAY. Legacy/existing DBs
    -- are flipped by the idempotent 's80-adr033-special-holiday-calendar-accrual' UPDATE block below.
    ('SPECIAL_HOLIDAY', 'AC', 'OK24', 5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage', '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'AC', 'OK26', 5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage', '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'HK', 'OK24', 5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage', '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'HK', 'OK26', 5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage', '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'PROSA', 'OK24', 5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage', '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'PROSA', 'OK26', 5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage', '0001-01-01', false),
    -- CARE_DAY: 2 days, reset January, no carryover, not pro-rated
    -- S73 / TASK-7301 (D-A): full_day_only = TRUE — omsorgsdage are whole days ("hele dage").
    ('CARE_DAY', 'AC', 'OK24', 2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage', '0001-01-01', true),
    ('CARE_DAY', 'AC', 'OK26', 2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage', '0001-01-01', true),
    ('CARE_DAY', 'HK', 'OK24', 2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage', '0001-01-01', true),
    ('CARE_DAY', 'HK', 'OK26', 2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage', '0001-01-01', true),
    ('CARE_DAY', 'PROSA', 'OK24', 2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage', '0001-01-01', true),
    ('CARE_DAY', 'PROSA', 'OK26', 2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage', '0001-01-01', true),
    -- CHILD_SICK: whole sick days PER ILLNESS (is_per_episode; no yearly cap; QUAL-236): 2 under
    -- OK24, 3 under OK26 (from 1 April 2026), for every agreement. annual_quota holds the per-illness
    -- count, and it decides which day codes the Skema save and catalogue offer (day 1 up to
    -- min(whole quota, 3); DefaultEntitlementConfigs.ChildSickCodesOffered), so these values must
    -- agree with DefaultEntitlementConfigs.CreateChildSick (ADR-014). Stays hours-based per D-A
    -- (full_day_only FALSE).
    ('CHILD_SICK', 'AC', 'OK24', 2, 'IMMEDIATE', 1, 0, false, true, NULL, 'Barns sygedag – 2 dage pr. sygdomsforløb', '0001-01-01', false),
    -- shortcut(QUAL-BF-004): AC's OK26 child's-sick rule (3 days plus the call-home day) is agreed but its circular is pending; upgrade when the circular is issued (QUAL-236)
    ('CHILD_SICK', 'AC', 'OK26', 3, 'IMMEDIATE', 1, 0, false, true, NULL, 'Barns sygedag – 3 dage pr. sygdomsforløb (foreløbig)', '0001-01-01', false),
    ('CHILD_SICK', 'HK', 'OK24', 2, 'IMMEDIATE', 1, 0, false, true, NULL, 'Barns sygedag – 2 dage pr. sygdomsforløb', '0001-01-01', false),
    ('CHILD_SICK', 'HK', 'OK26', 3, 'IMMEDIATE', 1, 0, false, true, NULL, 'Barns sygedag – 3 dage pr. sygdomsforløb', '0001-01-01', false),
    ('CHILD_SICK', 'PROSA', 'OK24', 2, 'IMMEDIATE', 1, 0, false, true, NULL, 'Barns sygedag – 2 dage pr. sygdomsforløb', '0001-01-01', false),
    ('CHILD_SICK', 'PROSA', 'OK26', 3, 'IMMEDIATE', 1, 0, false, true, NULL, 'Barns sygedag – 3 dage pr. sygdomsforløb', '0001-01-01', false),
    -- SENIOR_DAY: 2 days/year for age 62+ (S37 TASK-3703 Bug #3 absorption 2026-05-21, Path B seed-side fix
    -- per interim-expert decision; previously paired-broken with quota=0 + min_age=60). Bug-with-no-past-impact.
    -- S73 / TASK-7301 (D-A): full_day_only = TRUE — seniordage are whole days ("hele dage").
    ('SENIOR_DAY', 'AC',    'OK24', 2, 'IMMEDIATE', 1, 0, false, false, 62, 'Seniordage – kræver alder 62+', '0001-01-01', true),
    ('SENIOR_DAY', 'AC',    'OK26', 2, 'IMMEDIATE', 1, 0, false, false, 62, 'Seniordage – kræver alder 62+', '0001-01-01', true),
    ('SENIOR_DAY', 'HK',    'OK24', 2, 'IMMEDIATE', 1, 0, false, false, 62, 'Seniordage – kræver alder 62+', '0001-01-01', true),
    ('SENIOR_DAY', 'HK',    'OK26', 2, 'IMMEDIATE', 1, 0, false, false, 62, 'Seniordage – kræver alder 62+', '0001-01-01', true),
    ('SENIOR_DAY', 'PROSA', 'OK24', 2, 'IMMEDIATE', 1, 0, false, false, 62, 'Seniordage – kræver alder 62+', '0001-01-01', true),
    ('SENIOR_DAY', 'PROSA', 'OK26', 2, 'IMMEDIATE', 1, 0, false, false, 62, 'Seniordage – kræver alder 62+', '0001-01-01', true),
    -- S37 TASK-3701 Bug #1 absorption: AC variants (AC_RESEARCH + AC_TEACHING) mirror AC base values
    -- per interim-expert decision 2026-05-21. Bug-with-no-past-impact under pre-launch posture.
    -- VACATION inherits Ferieloven (universal); other 4 inherit AC overenskomst by structural inheritance.
    -- S60 / ADR-030: MONTHLY_ACCRUAL reseed for the AC-variant codes that exist ONLY in init.sql
    -- (DefaultEntitlementConfigs factory covers AC/HK/PROSA only — see TASK-6003). Sentinel reseed, NOT supersession.
    -- S73 / TASK-7301 (D-A): the AC-variant CARE_DAY/SENIOR_DAY rows mirror the base TRUE flag.
    ('VACATION',        'AC_RESEARCH', 'OK24', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage',                  '0001-01-01', false),
    ('VACATION',        'AC_RESEARCH', 'OK26', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage',                  '0001-01-01', false),
    ('VACATION',        'AC_TEACHING', 'OK24', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage',                  '0001-01-01', false),
    ('VACATION',        'AC_TEACHING', 'OK26', 25, 'MONTHLY_ACCRUAL', 9, 5, false, false, NULL, 'Ferie – 25 dage',                  '0001-01-01', false),
    -- S80 / TASK-8001 (ADR-033 Slice 2, R1 — D11): CALENDAR-year accrual (reset_month 1, Cirkulære
    -- 021-24 §12), matching the AC/HK/PROSA literals above. The idempotent UPDATE below would flip
    -- these anyway, but the seed literal must match the end state (the SPRINT-80 seed-alignment note).
    ('SPECIAL_HOLIDAY', 'AC_RESEARCH', 'OK24',  5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage',       '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'AC_RESEARCH', 'OK26',  5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage',       '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'AC_TEACHING', 'OK24',  5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage',       '0001-01-01', false),
    ('SPECIAL_HOLIDAY', 'AC_TEACHING', 'OK26',  5, 'MONTHLY_ACCRUAL', 1, 0, false, false, NULL, 'Særlige feriedage – 5 dage',       '0001-01-01', false),
    ('CARE_DAY',        'AC_RESEARCH', 'OK24',  2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage',             '0001-01-01', true),
    ('CARE_DAY',        'AC_RESEARCH', 'OK26',  2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage',             '0001-01-01', true),
    ('CARE_DAY',        'AC_TEACHING', 'OK24',  2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage',             '0001-01-01', true),
    ('CARE_DAY',        'AC_TEACHING', 'OK26',  2, 'IMMEDIATE', 1, 0, false, false, NULL, 'Omsorgsdage – 2 dage',             '0001-01-01', true),
    -- CHILD_SICK: as AC above (2 per illness under OK24, 3 under OK26; the AC overenskomst they
    -- inherit, so their OK26 rows share AC's provisional label; QUAL-236).
    ('CHILD_SICK',      'AC_RESEARCH', 'OK24',  2, 'IMMEDIATE', 1, 0, false, true,  NULL, 'Barns sygedag – 2 dage pr. sygdomsforløb', '0001-01-01', false),
    -- shortcut(QUAL-BF-004): AC's OK26 child's-sick rule (3 days plus the call-home day) is agreed but its circular is pending; upgrade when the circular is issued (QUAL-236)
    ('CHILD_SICK',      'AC_RESEARCH', 'OK26',  3, 'IMMEDIATE', 1, 0, false, true,  NULL, 'Barns sygedag – 3 dage pr. sygdomsforløb (foreløbig)', '0001-01-01', false),
    ('CHILD_SICK',      'AC_TEACHING', 'OK24',  2, 'IMMEDIATE', 1, 0, false, true,  NULL, 'Barns sygedag – 2 dage pr. sygdomsforløb', '0001-01-01', false),
    -- shortcut(QUAL-BF-004): AC's OK26 child's-sick rule (3 days plus the call-home day) is agreed but its circular is pending; upgrade when the circular is issued (QUAL-236)
    ('CHILD_SICK',      'AC_TEACHING', 'OK26',  3, 'IMMEDIATE', 1, 0, false, true,  NULL, 'Barns sygedag – 3 dage pr. sygdomsforløb (foreløbig)', '0001-01-01', false),
    ('SENIOR_DAY',      'AC_RESEARCH', 'OK24',  2, 'IMMEDIATE', 1, 0, false, false, 62,   'Seniordage – kræver alder 62+',    '0001-01-01', true),
    ('SENIOR_DAY',      'AC_RESEARCH', 'OK26',  2, 'IMMEDIATE', 1, 0, false, false, 62,   'Seniordage – kræver alder 62+',    '0001-01-01', true),
    ('SENIOR_DAY',      'AC_TEACHING', 'OK24',  2, 'IMMEDIATE', 1, 0, false, false, 62,   'Seniordage – kræver alder 62+',    '0001-01-01', true),
    ('SENIOR_DAY',      'AC_TEACHING', 'OK26',  2, 'IMMEDIATE', 1, 0, false, false, 62,   'Seniordage – kræver alder 62+',    '0001-01-01', true)
ON CONFLICT (entitlement_type, agreement_code, ok_version, effective_from) DO NOTHING;

-- ============================================================
-- SPRINT 27 (Phase 4c.6): Sync-in-tx Read Projections
-- ============================================================
-- Projection tables for TimeEntryRegistered + AbsenceRegistered events,
-- written inside the same transaction that appends to `events` + `outbox_events`
-- so that GET endpoints satisfy read-your-write after a successful POST
-- (fixes the regression that caused S26 TASK-2604/TASK-2606 reverts).
--
-- Field set is a strict superset of (a) what the source events carry per
-- DomainEventBase + TimeEntryRegistered/AbsenceRegistered, and (b) what the
-- 5 read-side endpoints currently materialize from `IEventStore.ReadStreamAsync`
-- filters: SkemaEndpoints month GET, TimeEndpoints entries+absences GETs,
-- BalanceEndpoints summary, ComplianceEndpoints period.
--
-- `outbox_id BIGINT NOT NULL` is sourced from `outbox_events.outbox_id`
-- (BIGSERIAL) via INSERT ... RETURNING outbox_id in the same transaction.
-- It is GLOBAL (not per-service-monotonic) — per-stream/per-service ordering
-- comes from publisher-side filtering on (service_id, outbox_id).
-- Per-employee monotonic ordering is preserved by the `(employee_id, outbox_id)`
-- index, used by the no-date-filter Time GETs.

CREATE TABLE IF NOT EXISTS time_entries_projection (
    event_id                    UUID            PRIMARY KEY,
    employee_id                 TEXT            NOT NULL,
    date                        DATE            NOT NULL,
    hours                       NUMERIC(8,4)    NOT NULL,  -- S27 Step 7a P2 fix: 4 decimal places preserves sub-centesimal hours (e.g., 7.375h = 22.5min); the Skema save accepts any decimal that rounds to at least 0.0001, canonical events keep full precision, projection must too
    start_time                  TIME,
    end_time                    TIME,
    task_id                     TEXT,
    activity_type               TEXT,
    agreement_code              TEXT            NOT NULL,
    ok_version                  TEXT            NOT NULL,
    voluntary_unsocial_hours    BOOLEAN         NOT NULL DEFAULT false,
    occurred_at                 TIMESTAMPTZ     NOT NULL,
    actor_id                    TEXT,
    actor_role                  TEXT,
    correlation_id              UUID,
    outbox_id                   BIGINT          NOT NULL,
    -- S145 / A0 (QUAL-192, QUAL-194): WHICH KIND OF ROW this is, and WHETHER it is still the
    -- current one. In plain terms: a Skema cell (one employee + one day + one task) holds ONE
    -- number, and saving it again must REPLACE the old number, not add a second row beside it
    -- (before S145 every re-save left both rows and every server-side total counted both).
    -- But a row written by POST /api/time-entries is a different thing: each such registration
    -- is a separate piece of work and stays ADDITIVE even when it happens to carry a task id.
    -- `source` is what tells the two apart, so the "one current row" rule below can apply to
    -- Skema cells only. Allowed values are 'SKEMA' and 'TIME_POST' (the CHECK at the end of
    -- this table); the C# names are HoursSource.Skema / HoursSource.TimePost.
    --   * DEFAULT 'TIME_POST' (R28/N4) is the truthful class of every pre-S145 row: the table
    --     was append-per-event, so every row was additive. It is also what lets the column be
    --     added to an existing table (a NOT NULL column with no default cannot be added to a
    --     populated one), keeps the many raw-INSERT test fixtures that omit the column meaning
    --     what they always meant, and means the partial unique index below selects no legacy
    --     row, so creating it can never fail. The cost: a future Skema writer that forgets to
    --     stamp 'SKEMA' would silently be additive; the Resave_Entry_* tests pin that.
    source                      TEXT            NOT NULL DEFAULT 'TIME_POST',
    -- Set to the outbox_id of the re-save that REPLACED this row, or of the clear
    -- (TimeEntryCleared) that EMPTIED its cell; NULL while the row is the current value of its
    -- cell. A replaced or cleared row is KEPT, not deleted, so the audit trail and a replay by
    -- event id can still read exactly what a calculation was fed (ADR-028 D6). Every read that
    -- totals hours counts current rows only.
    superseded_by_outbox_id     BIGINT          NULL,
    CONSTRAINT time_entries_projection_source_check CHECK (source IN ('SKEMA', 'TIME_POST'))
);
-- The "one current row per Skema cell" index (ux_time_entries_proj_current_skema_cell) is
-- created in the S145 segment further down, after the two columns above are guaranteed to
-- exist on every path (an existing database skips this CREATE TABLE, so an index here that
-- names `source` would fail there). It is listed with this table in docs/generated/db-schema.md.
CREATE INDEX IF NOT EXISTS idx_time_entries_proj_emp_date_outbox
    ON time_entries_projection(employee_id, date, outbox_id);
CREATE INDEX IF NOT EXISTS idx_time_entries_proj_emp_outbox
    ON time_entries_projection(employee_id, outbox_id);

CREATE TABLE IF NOT EXISTS absences_projection (
    event_id                    UUID            PRIMARY KEY,
    employee_id                 TEXT            NOT NULL,
    date                        DATE            NOT NULL,
    absence_type                TEXT            NOT NULL,
    hours                       NUMERIC(8,4)    NOT NULL,  -- S27 Step 7a P2 fix: see time_entries_projection.hours comment
    -- S66 / ADR-032 D2: the AUTHORITATIVE per-absence consumption record (feriedage),
    -- computed at booking via the dated per-day system norm (D1) and recorded verbatim —
    -- all read surfaces sum this column; no re-derivation, replay-deterministic. NULLABLE:
    -- pre-S66 rows carry NULL until backfilled to the convention in force when written
    -- (hours / 7.4, rounded 4dp — recorded once, never revalued). Revaluation on a
    -- fullDayHours-affecting profile change (D4) overwrites this value in-tx.
    feriedage                   NUMERIC(8,4)    NULL,
    agreement_code              TEXT            NOT NULL,
    ok_version                  TEXT            NOT NULL,
    occurred_at                 TIMESTAMPTZ     NOT NULL,
    actor_id                    TEXT,
    actor_role                  TEXT,
    correlation_id              UUID,
    outbox_id                   BIGINT          NOT NULL,
    -- S145 / A0 (QUAL-192, QUAL-193, QUAL-194): same two columns and the same reasoning as
    -- time_entries_projection (read that table's comment first). In plain terms: a Skema
    -- absence cell (one employee + one day + one absence type) holds ONE value, and saving it
    -- again REPLACES the old row instead of adding a second one that every total and the
    -- vacation quota counted twice. An absence is only ever written by Skema today, but the
    -- column is kept symmetrical so the same rule and the same reader filter apply to both
    -- tables. Allowed values: 'SKEMA' and 'TIME_POST' (CHECK at the end of this table);
    -- DEFAULT 'TIME_POST' for the reasons given on the sibling table (R28/N4).
    source                      TEXT            NOT NULL DEFAULT 'TIME_POST',
    -- outbox_id of the re-save that REPLACED this row, or of the clear (AbsenceCleared) that
    -- EMPTIED its cell; NULL while it is the current value. Replaced and cleared rows are kept
    -- for replay and audit (ADR-028 D6). The vacation settlement and every quota total count
    -- current rows only.
    superseded_by_outbox_id     BIGINT          NULL,
    CONSTRAINT absences_projection_source_check CHECK (source IN ('SKEMA', 'TIME_POST'))
);
-- The "one current row per Skema cell" index (ux_absences_proj_current_skema_cell) is created
-- in the S145 segment further down, for the same reason as the time-entries one above.
CREATE INDEX IF NOT EXISTS idx_absences_proj_emp_date_outbox
    ON absences_projection(employee_id, date, outbox_id);
CREATE INDEX IF NOT EXISTS idx_absences_proj_emp_outbox
    ON absences_projection(employee_id, outbox_id);

-- ============================================================
-- SPRINT 56 (TASK-5602A): Self-recorded work-time projection
-- ============================================================
-- Read-path projection for "Arbejdstid" self-recorded work time, fed by WorkTimeRegistered
-- (ADR-018 D13 sync-in-tx). Unlike time_entries_projection, this is a LATEST-WINS aggregate
-- per (employee_id, date): re-saving a day emits a NEW superseding event, and the projection
-- holds ONLY the latest state (one row per day, overwritten in place). outbox_id carries event
-- ordering so a stale event never overwrites a newer one (apply only when incoming
-- outbox_id >= stored).
--
-- A day EMPTIED by a Skema save (WorkTimeCleared, owner Q2) is KEPT and marked, not deleted:
-- cleared_by_outbox_id and outbox_id both become the clear's outbox_id. The row is current only
-- while cleared_by_outbox_id is NULL, and every reader counts current rows only. Keeping it is
-- what stops the startup rebuild (ProjectionBackfillService) from replaying an older registration
-- over a day that was cleared after the rebuild read its events: the advanced outbox_id refuses it. Registering the day again overwrites the row and sets
-- the marker back to NULL.
--
-- S145 / A0 correction of the former "time_entries_projection is append-per-event" remark:
-- a Skema cell (employee + date + task) in time_entries_projection is ALSO latest-wins now,
-- but by a different mechanism: a re-save inserts a new row and marks the old one superseded
-- (superseded_by_outbox_id), and a clear marks the current row without inserting one, so the
-- replaced and cleared rows are RETAINED for replay and audit rather than overwritten. Rows
-- written by POST /api/time-entries (TIME_POST) stay ADDITIVE (one row per event, never
-- superseded). The same holds for absences_projection. See ADR-028 D6 and the S145 segment
-- further down.
CREATE TABLE IF NOT EXISTS work_time_projection (
    employee_id     TEXT            NOT NULL,
    date            DATE            NOT NULL,
    intervals       JSONB           NOT NULL DEFAULT '[]'::jsonb,  -- [{ "start":"HH:mm", "end":"HH:mm" }, ...]
    occurred_at     TIMESTAMPTZ     NOT NULL,
    actor_id        TEXT,
    actor_role      TEXT,
    correlation_id  UUID,
    outbox_id       BIGINT          NOT NULL,                      -- event ordering / latest-wins guard
    cleared_by_outbox_id BIGINT     NULL,                          -- the clearing WorkTimeCleared's outbox_id; NULL while current
    PRIMARY KEY (employee_id, date)
);
-- PK (employee_id, date) already serves month-range reads (employee_id + date BETWEEN).

-- ============================================================
-- SPRINT 17: Overtime Governance & Compensation Model
-- ============================================================

-- Overtime balance tracking (separate from flex balance)
CREATE TABLE IF NOT EXISTS overtime_balances (
    balance_id          UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL,
    agreement_code      TEXT        NOT NULL,
    period_year         INT         NOT NULL,
    accumulated         DECIMAL     NOT NULL DEFAULT 0,
    paid_out            DECIMAL     NOT NULL DEFAULT 0,
    afspadsering_used   DECIMAL     NOT NULL DEFAULT 0,
    compensation_model  TEXT        NOT NULL DEFAULT 'AFSPADSERING',
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (employee_id, period_year),
    -- S122 / TASK-12200 (P6 compensation-vocabulary authority gap) construction-enforcement:
    -- greenfield bakes the CHECK; the guarded DROP/ADD ALTER below lands the SAME named
    -- constraint on legacy DBs — the exact idiom of entitlement_configs_full_day_only_types.
    CONSTRAINT overtime_balances_compensation_model_check
        CHECK (compensation_model IN ('AFSPADSERING', 'UDBETALING'))
);
CREATE INDEX IF NOT EXISTS idx_overtime_balances_employee
    ON overtime_balances(employee_id);

-- S122 / TASK-12200 (P6 compensation-vocabulary authority gap): same closed vocabulary as
-- agreement_configs.default_compensation_model (AFSPADSERING | UDBETALING). Guarded named CHECK
-- in the init.sql house form (DROP-then-ADD) for legacy/rerun-DB reach. The guarded SET DEFAULT
-- corrects the S17 inversion on a legacy DB (inline DEFAULT only lands greenfield — Step-7a Codex).
ALTER TABLE overtime_balances
ALTER COLUMN compensation_model SET DEFAULT 'AFSPADSERING';

ALTER TABLE overtime_balances
DROP CONSTRAINT IF EXISTS overtime_balances_compensation_model_check;

ALTER TABLE overtime_balances
ADD CONSTRAINT overtime_balances_compensation_model_check
CHECK (compensation_model IN ('AFSPADSERING', 'UDBETALING'));

-- Overtime pre-approval tracking (workflow gate)
CREATE TABLE IF NOT EXISTS overtime_pre_approvals (
    id                  UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL,
    period_start        DATE        NOT NULL,
    period_end          DATE        NOT NULL,
    max_hours           DECIMAL     NOT NULL,
    approved_by         TEXT,
    approved_at         TIMESTAMPTZ,
    status              TEXT        NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING', 'APPROVED', 'REJECTED')),
    reason              TEXT,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_overtime_pre_approvals_employee
    ON overtime_pre_approvals(employee_id);
CREATE INDEX IF NOT EXISTS idx_overtime_pre_approvals_status
    ON overtime_pre_approvals(status);

-- Sprint 17: Compensation-specific wage type mappings (OK24)
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    -- Overtime payout vs afspadsering (HK/PROSA)
    ('OVERTIME_50_PAYOUT', 'SLS_0211', 'OK24', 'HK', 'Overtime 50% — monetary payout', '2020-01-01'),
    ('OVERTIME_50_PAYOUT', 'SLS_0211', 'OK24', 'PROSA', 'Overtime 50% — monetary payout', '2020-01-01'),
    ('OVERTIME_50_AFSPADSERING', 'SLS_0212', 'OK24', 'HK', 'Overtime 50% — time-off compensation', '2020-01-01'),
    ('OVERTIME_50_AFSPADSERING', 'SLS_0212', 'OK24', 'PROSA', 'Overtime 50% — time-off compensation', '2020-01-01'),
    ('OVERTIME_100_PAYOUT', 'SLS_0221', 'OK24', 'HK', 'Overtime 100% — monetary payout', '2020-01-01'),
    ('OVERTIME_100_PAYOUT', 'SLS_0221', 'OK24', 'PROSA', 'Overtime 100% — monetary payout', '2020-01-01'),
    ('OVERTIME_100_AFSPADSERING', 'SLS_0222', 'OK24', 'HK', 'Overtime 100% — time-off compensation', '2020-01-01'),
    ('OVERTIME_100_AFSPADSERING', 'SLS_0222', 'OK24', 'PROSA', 'Overtime 100% — time-off compensation', '2020-01-01'),
    -- Merarbejde payout vs afspadsering (AC)
    ('MERARBEJDE_PAYOUT', 'SLS_0311', 'OK24', 'AC', 'Merarbejde — monetary payout', '2020-01-01'),
    ('MERARBEJDE_AFSPADSERING', 'SLS_0312', 'OK24', 'AC', 'Merarbejde — time-off compensation', '2020-01-01'),
    ('MERARBEJDE_PAYOUT', 'SLS_0311', 'OK24', 'AC_RESEARCH', 'Merarbejde — monetary payout', '2020-01-01'),
    ('MERARBEJDE_AFSPADSERING', 'SLS_0312', 'OK24', 'AC_RESEARCH', 'Merarbejde — time-off compensation', '2020-01-01'),
    ('MERARBEJDE_PAYOUT', 'SLS_0311', 'OK24', 'AC_TEACHING', 'Merarbejde — monetary payout', '2020-01-01'),
    ('MERARBEJDE_AFSPADSERING', 'SLS_0312', 'OK24', 'AC_TEACHING', 'Merarbejde — time-off compensation', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- Sprint 17: Compensation-specific wage type mappings (OK26)
INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, description, effective_from) VALUES
    ('OVERTIME_50_PAYOUT', 'SLS_0211', 'OK26', 'HK', 'Overtime 50% — monetary payout', '2020-01-01'),
    ('OVERTIME_50_PAYOUT', 'SLS_0211', 'OK26', 'PROSA', 'Overtime 50% — monetary payout', '2020-01-01'),
    ('OVERTIME_50_AFSPADSERING', 'SLS_0212', 'OK26', 'HK', 'Overtime 50% — time-off compensation', '2020-01-01'),
    ('OVERTIME_50_AFSPADSERING', 'SLS_0212', 'OK26', 'PROSA', 'Overtime 50% — time-off compensation', '2020-01-01'),
    ('OVERTIME_100_PAYOUT', 'SLS_0221', 'OK26', 'HK', 'Overtime 100% — monetary payout', '2020-01-01'),
    ('OVERTIME_100_PAYOUT', 'SLS_0221', 'OK26', 'PROSA', 'Overtime 100% — monetary payout', '2020-01-01'),
    ('OVERTIME_100_AFSPADSERING', 'SLS_0222', 'OK26', 'HK', 'Overtime 100% — time-off compensation', '2020-01-01'),
    ('OVERTIME_100_AFSPADSERING', 'SLS_0222', 'OK26', 'PROSA', 'Overtime 100% — time-off compensation', '2020-01-01'),
    ('MERARBEJDE_PAYOUT', 'SLS_0311', 'OK26', 'AC', 'Merarbejde — monetary payout', '2020-01-01'),
    ('MERARBEJDE_AFSPADSERING', 'SLS_0312', 'OK26', 'AC', 'Merarbejde — time-off compensation', '2020-01-01'),
    ('MERARBEJDE_PAYOUT', 'SLS_0311', 'OK26', 'AC_RESEARCH', 'Merarbejde — monetary payout', '2020-01-01'),
    ('MERARBEJDE_AFSPADSERING', 'SLS_0312', 'OK26', 'AC_RESEARCH', 'Merarbejde — time-off compensation', '2020-01-01'),
    ('MERARBEJDE_PAYOUT', 'SLS_0311', 'OK26', 'AC_TEACHING', 'Merarbejde — monetary payout', '2020-01-01'),
    ('MERARBEJDE_AFSPADSERING', 'SLS_0312', 'OK26', 'AC_TEACHING', 'Merarbejde — time-off compensation', '2020-01-01')
ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;

-- ============================================================
-- SPRINT 20: Temporal Period Handling — Segment Manifest Framework (ADR-016)
-- ============================================================

-- Segment manifests: persistent record of how a calculation period was split at
-- effective-date boundaries before rule evaluation. One row per segmented calculation.
-- Audit linkage to specific export lines lives in audit_log.details.manifest_id
-- and in CalculationResult.ManifestId (event payload) — NOT in a payroll_export_lines
-- column, since payroll_export_lines is an in-memory C# model, not a DB table
-- (D10 amendment 2026-04-29 during Phase 1).
CREATE TABLE IF NOT EXISTS segment_manifests (
    manifest_id             UUID        PRIMARY KEY,
    period_start            DATE        NOT NULL,
    period_end              DATE        NOT NULL,
    employee_id             TEXT        NOT NULL,
    -- Allowed values: 'forward-calc' | 'retroactive-correction' | 'replay'
    -- No CHECK constraint — string enum is enforced in C# (project convention, per ADR-002)
    calculation_kind        TEXT        NOT NULL,
    -- Deduped list of boundary cause labels that triggered segmentation.
    -- Examples: 'OkTransition', 'AgreementConfigPromotion', 'PositionOverrideEffective',
    --           'EuWtdRulesetVersion', 'EntitlementPolicyChange', 'EmployeeProfileChange'
    boundary_cause_summary  TEXT[]      NOT NULL,
    created_at              TIMESTAMPTZ NOT NULL DEFAULT now(),
    -- Full segment detail: array of {segmentStart, segmentEnd, okVersion, configSnapshot, ...}
    -- Shape is defined and owned by the Payroll / PeriodPlanner domain (S20 implementation tasks)
    segments_jsonb          JSONB       NOT NULL,
    -- S145 / A7 (R29): the frozen INPUTS of the calculation this manifest describes. In plain
    -- terms: `segments_jsonb` records how the month was cut into pieces, but not what the
    -- calculation was fed (the opening flex balance, each piece's part-time fraction and
    -- agreement, which hours rows were read and a fingerprint of them, the agreement-config
    -- fingerprints, the arithmetic version, the settlement cutoff). Without those a replay
    -- cannot prove it re-ran the same calculation, so a replay reads them from here rather
    -- than asking the live database. The shape is the C# record
    -- StatsTid.SharedKernel.Segmentation.PlanInputs (owned by the Payroll / planner domain, like
    -- segments_jsonb). NULLABLE on purpose: a manifest written before S145 has no frozen
    -- inputs and a replay refuses it by name (`replay-manifest-without-frozen-inputs`) instead
    -- of silently recomputing from today's data. The event SegmentManifestCreated is the
    -- record of truth (ADR-016 D10); this column is its rebuildable projection.
    plan_inputs_jsonb       JSONB       NULL
);

CREATE INDEX IF NOT EXISTS idx_segment_manifests_employee_period
    ON segment_manifests (employee_id, period_start);

CREATE INDEX IF NOT EXISTS idx_segment_manifests_boundary_cause
    ON segment_manifests USING GIN (boundary_cause_summary);

-- =========================================================================
-- S22 / ADR-018 — one-shot guarded migration for D7 + D8 + D9.
--   D7: row-version column on local_agreement_profiles
--   D8: convert end-inclusive effective_to to end-exclusive (+1 day shift)
--   D9: extend audit-action enum to include MODIFIED
-- Guarded by schema_migrations ledger so re-runs of init.sql are idempotent.
-- All referenced tables exist by this point in the file.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s22-d7-d8-d9', 'ADR-018: row-version + end-exclusive + MODIFIED audit action')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- D7: row-version column. Existing rows get DEFAULT 1 automatically.
    ALTER TABLE local_agreement_profiles
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 1;

    -- D8: convert end-inclusive effective_to to end-exclusive.
    UPDATE local_agreement_profiles
    SET effective_to = effective_to + INTERVAL '1 day'
    WHERE effective_to IS NOT NULL;

    -- D9: extend audit-action enum to MODIFIED.
    ALTER TABLE local_agreement_profile_audit
    DROP CONSTRAINT IF EXISTS local_agreement_profile_audit_action_check;

    ALTER TABLE local_agreement_profile_audit
    ADD CONSTRAINT local_agreement_profile_audit_action_check
    CHECK (action IN ('CREATED', 'MODIFIED', 'SUPERSEDED', 'DEACTIVATED', 'MIGRATED_FROM_LEGACY'));
END
$$;

-- =========================================================================
-- S25 / ADR-019 (pending) — one-shot guarded migration for D2.2.
--   Part A: row-version BIGINT on 4 admin-config tables (agreement_configs,
--           position_override_configs, wage_type_mappings, entitlement_configs).
--   Part B: version-transition columns (version_before / version_after) on
--           3 admin-config audit tables.
-- Mirrors the s22-d7-d8-d9 pattern. Guarded by schema_migrations ledger so
-- re-runs of init.sql are idempotent. All referenced tables exist by this
-- point in the file.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s25-d2-2-version', 'ADR-019 (pending): row-version on admin-config surfaces + audit version-transition columns')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Part A: row-version BIGINT on 4 admin-config tables.
    -- Existing rows backfill to version=1 via DEFAULT.
    ALTER TABLE agreement_configs
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 1;

    ALTER TABLE position_override_configs
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 1;

    ALTER TABLE wage_type_mappings
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 1;

    -- entitlement_configs: schema-only per ADR-019. Admin CRUD endpoints
    -- (and v3 (conn, tx, expectedVersion) overload) are wired in a future
    -- sprint when admin CRUD becomes motivated.
    ALTER TABLE entitlement_configs
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 1;

    -- Part B: audit version-transition columns on 3 audit tables.
    -- Nullable — old audit rows + ForcedRollbackHarness v2 audit calls leave
    -- them NULL; v3 audit overload populates the version pair.
    ALTER TABLE agreement_config_audit
    ADD COLUMN IF NOT EXISTS version_before BIGINT NULL,
    ADD COLUMN IF NOT EXISTS version_after BIGINT NULL;

    ALTER TABLE position_override_config_audit
    ADD COLUMN IF NOT EXISTS version_before BIGINT NULL,
    ADD COLUMN IF NOT EXISTS version_after BIGINT NULL;

    ALTER TABLE wage_type_mapping_audit
    ADD COLUMN IF NOT EXISTS version_before BIGINT NULL,
    ADD COLUMN IF NOT EXISTS version_after BIGINT NULL;
END
$$;

-- =========================================================================
-- S29 / ADR-020 D1+D2+D3 — wage-type-mapping effective-dating + supersession.
--   Step (a): add mapping_id (UUID surrogate PK) + effective_from + effective_to;
--             backfill existing rows; set NOT NULL on mapping_id + effective_from.
--   Step (b): drop composite PK; add PK on mapping_id; add partial-unique-index
--             on natural key WHERE effective_to IS NULL (S21 D2.1 pattern) +
--             full unique on (natural_key, effective_from) for ADR-020 D3
--             ON CONFLICT DO NOTHING conflict target.
--   Step (c): widen wage_type_mapping_audit.action CHECK to add SUPERSEDED
--             (S22 local_agreement_profile_audit precedent).
-- Guarded by schema_migrations ledger so re-runs of init.sql are idempotent.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s29-d1-wtm-effective-dating', 'ADR-020: wage_type_mappings effective-dating + supersession + audit SUPERSEDED action')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Step (a): add columns nullable, backfill, then enforce NOT NULL on the
    -- two columns that must always be set. effective_to stays nullable —
    -- NULL means "currently open / unbounded above."
    ALTER TABLE wage_type_mappings
    ADD COLUMN IF NOT EXISTS mapping_id     UUID,
    ADD COLUMN IF NOT EXISTS effective_from DATE,
    ADD COLUMN IF NOT EXISTS effective_to   DATE;

    UPDATE wage_type_mappings
    SET mapping_id = gen_random_uuid(),
        effective_from = DATE '2020-01-01'
    WHERE mapping_id IS NULL OR effective_from IS NULL;

    ALTER TABLE wage_type_mappings
    ALTER COLUMN mapping_id     SET NOT NULL,
    ALTER COLUMN effective_from SET NOT NULL;

    -- Step (b): swap composite PK for surrogate UUID PK + add the two indexes.
    -- The PK swap requires drop-then-add; constraint name is the implicit
    -- table-name-based default ("wage_type_mappings_pkey").
    ALTER TABLE wage_type_mappings
    DROP CONSTRAINT IF EXISTS wage_type_mappings_pkey;

    ALTER TABLE wage_type_mappings
    ADD CONSTRAINT wage_type_mappings_pkey PRIMARY KEY (mapping_id);

    -- At most one open row per natural key (current-row uniqueness).
    CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_open
        ON wage_type_mappings (time_type, ok_version, agreement_code, position)
        WHERE effective_to IS NULL;

    -- ADR-020 D3 conflict target: forbids duplicate history rows on the same
    -- natural key + effective_from tuple, including across closed predecessors.
    CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_history
        ON wage_type_mappings (time_type, ok_version, agreement_code, position, effective_from);

    -- Step (c): widen audit-action CHECK to include SUPERSEDED. CHECK
    -- constraints don't support IF NOT EXISTS on ADD; use conditional
    -- DROP-if-exists + ADD with a v2 name (mirrors S22 D9 audit-action
    -- widening pattern at local_agreement_profile_audit).
    ALTER TABLE wage_type_mapping_audit
    DROP CONSTRAINT IF EXISTS wage_type_mapping_audit_action_check;

    ALTER TABLE wage_type_mapping_audit
    DROP CONSTRAINT IF EXISTS wage_type_mapping_audit_action_check_v2;

    ALTER TABLE wage_type_mapping_audit
    ADD CONSTRAINT wage_type_mapping_audit_action_check_v2
    CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED'));
END
$$;

-- =========================================================================
-- S30 / ADR-021 D1+D2+D3 — entitlement-configs effective-dating + supersession.
--   Step (a): add effective_from + effective_to to entitlement_configs;
--             backfill existing rows; set NOT NULL on effective_from.
--   Step (b): drop the legacy composite UNIQUE constraint
--             (entitlement_type, agreement_code, ok_version); add
--             partial-unique-index on natural key WHERE effective_to IS NULL
--             (S21 D2.1 pattern) + full unique on (natural_key, effective_from)
--             for ADR-021 D3 ON CONFLICT DO NOTHING conflict target.
-- entitlement_config_audit table is brand-new in S30 — created by the base
-- CREATE TABLE block above with version_before/version_after + SUPERSEDED
-- action pre-baked, so no audit-table ALTER is required here.
-- Guarded by schema_migrations ledger so re-runs of init.sql are idempotent.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s30-d2-ec-effective-dating', 'ADR-021: entitlement_configs effective-dating + supersession + new audit table')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Step (a): add effective-dating columns. effective_from gets DEFAULT
    -- '0001-01-01' so existing rows backfill automatically (matches the
    -- greenfield CREATE TABLE default; sentinel pre-launch anchor per
    -- PLAN-s30 exclusions table). effective_to stays nullable —
    -- NULL means "currently open / unbounded above."
    ALTER TABLE entitlement_configs
    ADD COLUMN IF NOT EXISTS effective_from DATE NOT NULL DEFAULT '0001-01-01',
    ADD COLUMN IF NOT EXISTS effective_to   DATE;

    -- Step (b): drop the legacy composite UNIQUE constraint that prevented
    -- multiple history rows per natural key. Default constraint name follows
    -- PostgreSQL convention "<table>_<col1>_<col2>_..._key" for inline UNIQUE,
    -- but PostgreSQL truncates identifiers to 63 chars. The full conventional
    -- name (..._ok_version_key) is 65 chars and truncates to 63 chars dropping
    -- the trailing "key" suffix. We DROP both forms to handle any legacy DB.
    ALTER TABLE entitlement_configs
    DROP CONSTRAINT IF EXISTS entitlement_configs_entitlement_type_agreement_code_ok_version_key;

    ALTER TABLE entitlement_configs
    DROP CONSTRAINT IF EXISTS entitlement_configs_entitlement_type_agreement_code_ok_version_;

    -- At most one open row per natural key (current-row uniqueness).
    CREATE UNIQUE INDEX IF NOT EXISTS idx_ec_natural_key_open
        ON entitlement_configs (entitlement_type, agreement_code, ok_version)
        WHERE effective_to IS NULL;

    -- ADR-021 D3 conflict target: forbids duplicate history rows on the same
    -- natural key + effective_from tuple, including across closed predecessors.
    CREATE UNIQUE INDEX IF NOT EXISTS idx_ec_natural_key_history
        ON entitlement_configs (entitlement_type, agreement_code, ok_version, effective_from);
END
$$;

-- =========================================================================
-- S68 / ADR-033 slice 1a (Step-7a Codex c2 B1) — VACATION reset_month must be 9.
--   The Danish vacation year is statutorily fixed at 1 Sep – 31 Aug (samtidighedsferie,
--   LBK 152/2024 § 4); the §21/§24 settlement boundary (31 Dec of the ferieår-end year) is
--   built on reset_month = 9 for VACATION, and the close poller reads the LIVE config's
--   reset_month while settlement valuation reads the DATED closed-year config — a non-9
--   VACATION reset_month would let the two diverge. The base CREATE TABLE bakes the CHECK
--   for greenfield DBs; `CREATE TABLE IF NOT EXISTS` is a no-op on a legacy DB, so this
--   schema_migrations-guarded ALTER lands the SAME CHECK there (the legacy backstop the
--   inline CHECK alone cannot reach). Any pre-existing non-9 VACATION row is a
--   legally-malformed config that should never have been accepted — remediated to 9 (the
--   only lawful value) BEFORE the ADD so the constraint validates. Idempotent (ledger-guarded
--   + DROP-then-ADD covers both greenfield, where the CREATE already baked it, and legacy).
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s68-vacation-reset-month-check', 'ADR-033: VACATION reset_month pinned to 9 (statutory ferieår); §21/§24 boundary soundness')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    UPDATE entitlement_configs
    SET reset_month = 9
    WHERE entitlement_type = 'VACATION' AND reset_month <> 9;

    ALTER TABLE entitlement_configs
    DROP CONSTRAINT IF EXISTS entitlement_configs_vacation_reset_month;

    ALTER TABLE entitlement_configs
    ADD CONSTRAINT entitlement_configs_vacation_reset_month
    CHECK (entitlement_type <> 'VACATION' OR reset_month = 9);
END
$$;

-- =========================================================================
-- S35 / D1 — users.version row-version column for ADR-018 D7 row-version +
--   If-Match optimistic concurrency on /api/admin/users (ADR-019 D2).
-- The base CREATE TABLE block (above, L456-470) bakes `version BIGINT NOT NULL
-- DEFAULT 1` into greenfield databases. On upgrade, `CREATE TABLE IF NOT EXISTS`
-- skips the existing users row → the column would otherwise never land. This
-- block carries the explicit ADD COLUMN path that the IF NOT EXISTS CREATE
-- cannot reach on legacy databases. Mirrors the S22/S25 ALTER pattern.
-- users_audit (above, L610-623) is a new-in-S35 table whose `CREATE TABLE IF
-- NOT EXISTS` is sufficient for any database state — no ALTER required for
-- the audit table itself.
--
-- Step 7a cycle 1 absorption (Codex BLOCKER-1): closed the production upgrade
-- gap that the greenfield-only ledger insert previously masked.
-- Step 7a cycle 2 absorption (Codex BLOCKER-1 cycle-2 missed-facts): the
-- ALTER is now UNCONDITIONAL (above the IF NOT FOUND guard) so it repairs
-- DBs that ran the pre-cycle-1 form of init.sql against a legacy schema —
-- such DBs hold the s35-d1-users-version-and-audit ledger row WITHOUT
-- users.version. Putting ALTER above the guard makes it idempotent across
-- all states (ADD COLUMN IF NOT EXISTS is a no-op when the column already
-- exists). The ledger INSERT + guard still bound any FUTURE one-shot
-- repair work to a single run.
-- =========================================================================
DO $$
BEGIN
    -- Unconditional repair — runs whether or not the ledger row already
    -- exists. Idempotent via ADD COLUMN IF NOT EXISTS. Existing rows
    -- backfill to version=1 via DEFAULT (matches S22 backfill shape).
    ALTER TABLE users
    ADD COLUMN IF NOT EXISTS version BIGINT NOT NULL DEFAULT 1;

    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s35-d1-users-version-and-audit', 'ADR-018 D7 / ADR-019 D2: row-version + If-Match optimistic concurrency on /api/admin/users + users_audit')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Future one-shot work for this migration goes here (none today —
    -- the ALTER above is the entire migration body, lifted out of the
    -- guard for repair idempotency).
END
$$;

-- =========================================================================
-- S40 / ADR-024 D1 + D2 — role_config_overrides table (role-within-agreement
--   layer between agreement_configs and position_override_configs in the
--   ConfigResolutionService chain — S41 cutover wires it up). 5th versioned-
--   config table after WTM (S29) / EntitlementConfig (S30) /
--   EmployeeProfile (S31) / UserAgreementCode (S34).
--
-- Schema per ADR-024 L38: 6 boolean disablers + tri-state
-- merarbejde_compensation_right (D2) + 3 quantitative nullable overrides (ADR-024 listed four; the flex-carryover one retired in S148, ADR-043 D6).
-- Composite natural key (employment_category, agreement_code, ok_version).
--
-- Audit columns follow agreement_config_audit pattern (actor_id, actor_role,
-- timestamp) at init.sql:1116-1125. Version-transition columns per ADR-019 D8.
-- =========================================================================

CREATE TABLE IF NOT EXISTS role_config_overrides (
    override_id              UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    employment_category      TEXT         NOT NULL,
    agreement_code           TEXT         NOT NULL,
    ok_version               TEXT         NOT NULL,
    effective_from           DATE         NOT NULL DEFAULT '0001-01-01',
    effective_to             DATE         NULL,   -- end-exclusive; NULL = open
    version                  BIGINT       NOT NULL DEFAULT 1,
    -- D2 tri-state
    merarbejde_compensation_right TEXT    NULL CHECK (merarbejde_compensation_right IN ('CONTRACTUAL', 'DISCRETIONARY', 'NONE')),
    -- 6 Boolean disablers per ADR-024 L38 (NULL = inherit from agreement_configs)
    has_merarbejde           BOOLEAN      NULL,
    has_overtime             BOOLEAN      NULL,
    has_evening_supplement   BOOLEAN      NULL,
    has_night_supplement     BOOLEAN      NULL,
    has_weekend_supplement   BOOLEAN      NULL,
    has_holiday_supplement   BOOLEAN      NULL,
    -- Quantitative nullable overrides per ADR-024 L38 (NULL = inherit from agreement_configs)
    -- Explicit precision per S27 Step 7a cycle-2 lossy-NUMERIC absorption.
    weekly_norm_hours        NUMERIC(5,2) NULL,
    -- Audit metadata
    created_at               TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    created_by               TEXT         NOT NULL,
    created_by_role          TEXT         NOT NULL
);

-- Partial-unique-index: only one ACTIVE row per natural key (D2.1 pattern from S21).
CREATE UNIQUE INDEX IF NOT EXISTS idx_role_config_overrides_live
    ON role_config_overrides (employment_category, agreement_code, ok_version)
    WHERE effective_to IS NULL;

-- History-unique-index: one row per natural key per effective_from
-- (ADR-021 D3 conflict-target pattern).
CREATE UNIQUE INDEX IF NOT EXISTS idx_role_config_overrides_history
    ON role_config_overrides (employment_category, agreement_code, ok_version, effective_from);

-- Audit table mirrors agreement_config_audit shape + ADR-019 D8 version-transition columns.
CREATE TABLE IF NOT EXISTS role_config_override_audit (
    audit_id                 BIGSERIAL    PRIMARY KEY,
    override_id              UUID         NOT NULL REFERENCES role_config_overrides(override_id),
    action                   TEXT         NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'SUPERSEDED', 'SOFT_DELETED')),
    version_before           BIGINT       NULL,  -- per ADR-019 D8
    version_after            BIGINT       NULL,
    previous_data            JSONB        NULL,
    new_data                 JSONB        NULL,
    actor_id                 TEXT         NOT NULL,
    actor_role               TEXT         NOT NULL,
    timestamp                TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_role_config_override_audit_override
    ON role_config_override_audit(override_id);

-- Ledger entry for s40-d1.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s40-d1-role-config-overrides', 'ADR-024 D1 + D2: role-within-agreement layer + tri-state MerarbejdeCompensationRight + audit')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- S40 / TASK-4005 — Greenfield seed for role_config_overrides.
-- 4 AC strata × 2 OK versions = 8 rows. Standard category NOT seeded — ConfigResolutionService
-- falls through to agreement_configs when no row matches.
-- Tri-state values per ADR-024 L46-50 (PROVISIONAL pending Phase B):
--   Fuldmægtig       → CONTRACTUAL (documents the encoded default explicitly)
--   Specialkonsulent → DISCRETIONARY (PROVISIONAL pending Phase B cirkulær cite)
--   Chefkonsulent    → NONE         (PROVISIONAL pending Phase B cirkulær cite)
--   Kontorchef       → NONE         (PROVISIONAL pending Phase B cirkulær cite)
-- All other override columns (booleans + quantitative) stay NULL → inherit from agreement_configs.
-- effective_from = '0001-01-01' per the history-covering anchor convention (post-S33
-- EmployeeProfileSeeder pattern — first PUT after seed triggers Case C cross-day cleanly).
-- Source-register bug_correction_history annotations land at sprint close (TASK-4007).
INSERT INTO role_config_overrides (employment_category, agreement_code, ok_version, effective_from, merarbejde_compensation_right, created_by, created_by_role) VALUES
    ('Fuldmægtig',       'AC', 'OK24', '0001-01-01', 'CONTRACTUAL',   'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Fuldmægtig',       'AC', 'OK26', '0001-01-01', 'CONTRACTUAL',   'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Specialkonsulent', 'AC', 'OK24', '0001-01-01', 'DISCRETIONARY', 'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Specialkonsulent', 'AC', 'OK26', '0001-01-01', 'DISCRETIONARY', 'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Chefkonsulent',    'AC', 'OK24', '0001-01-01', 'NONE',          'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Chefkonsulent',    'AC', 'OK26', '0001-01-01', 'NONE',          'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Kontorchef',       'AC', 'OK24', '0001-01-01', 'NONE',          'SYSTEM_SEED', 'SYSTEM_SEED'),
    ('Kontorchef',       'AC', 'OK26', '0001-01-01', 'NONE',          'SYSTEM_SEED', 'SYSTEM_SEED')
ON CONFLICT DO NOTHING;

-- S148 C-11 / ADR-043 D4 — the starting HR facts (employee_hr_facts) of the 19 users this file seeds,
-- named by an explicit list, never every users row: tests re-apply this file to live databases, and a
-- row for a test-created user would make that test's DELETE FROM users fail (23503; the table
-- references users with no cascade). A user added to the users seed needs a line here too.
-- One open row each, from the history-covering anchor 0001-01-01, so no month gains a boundary.
-- The regime: HK and PROSA OVERTIME; the AC family (AC, or a code starting AC_) the
-- merarbejde_compensation_right of the live role_config_overrides row of the user's category and OK
-- version (ADR-024's rows, above), NULL when the category has none ('Standard', which every seeded user
-- has, so the 8 AC users start NULL: "missing" in the editor, HRP-025); NULL for any other code.
-- The values are provisional (ADR-043 provisional item 5). No audit row and no event: greenfield seed
-- data, as the seeds above. A product-created user gets no row; HR records it at hire.
-- shortcut(QUAL-BF-010): every seeded person is on the flex scheme (R-17); upgrade when a central source lists the positions off flex, or HR has recorded the exceptions (HRP-026)
INSERT INTO employee_hr_facts (employee_id, overtime_regime, on_flex_scheme, effective_from)
SELECT u.user_id,
       CASE
           WHEN u.agreement_code IN ('HK', 'PROSA') THEN 'OVERTIME'
           WHEN u.agreement_code = 'AC' OR starts_with(u.agreement_code, 'AC_') THEN rco.merarbejde_compensation_right
       END,
       TRUE,
       DATE '0001-01-01'
FROM users u
LEFT JOIN role_config_overrides rco
       ON rco.employment_category = u.employment_category
      AND rco.agreement_code = 'AC'
      AND rco.ok_version = u.ok_version
      AND rco.effective_to IS NULL
WHERE u.user_id IN ('admin01', 'admin02', 'ladm01', 'ladm02', 'hr01', 'hr02', 'mgr01', 'mgr02', 'mgr03',
                    'emp001', 'emp002', 'emp003', 'emp004', 'emp005', 'emp006', 'emp007', 'emp008', 'emp009', 'emp010')
ON CONFLICT DO NOTHING;

-- =========================================================================
-- S40 / ADR-024 D7 — overtime_pre_approvals extension + overtime_authorization_audit.
-- Adds 4 columns to overtime_pre_approvals (S17 introduction at L1504) and
-- creates a new companion audit table. Per ADR-024 D7 L211-216:
--   - authorization_mode CHECK ('PRIOR_APPROVAL', 'POST_HOC_NECESSITY')
--   - necessity_reason (required when mode=POST_HOC_NECESSITY at endpoint layer)
--   - acknowledged_at + acknowledged_by (for post-hoc necessity acknowledgments)
-- New endpoint POST /api/overtime-pre-approvals/{id}/acknowledge-necessity
-- lands in S41 cutover; S40 ships schema only.
--
-- FK target verified: overtime_pre_approvals(id) per init.sql:1504-1515
-- (Step 0b cycle 1 absorption — earlier draft incorrectly used pre_approval_id).
-- Audit shape follows agreement_config_audit pattern at init.sql:1116-1125.
-- =========================================================================

-- Idempotent ALTER for the existing overtime_pre_approvals table.
ALTER TABLE overtime_pre_approvals
    ADD COLUMN IF NOT EXISTS authorization_mode TEXT NOT NULL DEFAULT 'PRIOR_APPROVAL' CHECK (authorization_mode IN ('PRIOR_APPROVAL', 'POST_HOC_NECESSITY')),
    ADD COLUMN IF NOT EXISTS necessity_reason TEXT NULL,
    ADD COLUMN IF NOT EXISTS acknowledged_at TIMESTAMPTZ NULL,
    ADD COLUMN IF NOT EXISTS acknowledged_by TEXT NULL;

CREATE TABLE IF NOT EXISTS overtime_authorization_audit (
    audit_id                 BIGSERIAL    PRIMARY KEY,
    pre_approval_id          UUID         NOT NULL REFERENCES overtime_pre_approvals(id),
    action                   TEXT         NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'NECESSITY_ACKNOWLEDGED')),
    version_before           BIGINT       NULL,
    version_after            BIGINT       NULL,
    previous_data            JSONB        NULL,
    new_data                 JSONB        NULL,
    actor_id                 TEXT         NOT NULL,
    actor_role               TEXT         NOT NULL,
    timestamp                TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_overtime_authorization_audit_pre_approval
    ON overtime_authorization_audit(pre_approval_id);

-- Ledger entry for s40-d7.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s40-d7-overtime-authorization-extension', 'ADR-024 D7: overtime_pre_approvals authorization_mode + necessity acknowledgment columns + audit table')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S43 / ADR-026 D1 — audit_projection table (Phase 4e audit visibility surface).
--
-- 3rd projection table after time_entries_projection + absences_projection
-- (S27 sync-in-tx pattern per ADR-018 D13). Path C event-projection per
-- ADR-026 (path A/B intentionally avoided to prevent the cross-process issues
-- that derailed ADR-024).
--
-- 13 columns matching ADR-026 D1 schema at L40-65. visibility_scope CHECK
-- constraint enforces the 3-tier semantic at insert time; the companion
-- chk_target_org_required_when_tenant CHECK constraint enforces that
-- TENANT_TARGETED rows MUST have target_org_id NOT NULL (and global rows
-- may have target_org_id NULL).
--
-- 5 partial indexes covering: (a) target-org-scoped queries; (b) global-
-- tenant-visible scans; (c) actor-org-scoped queries (per ADR-026 D5
-- secondary scope-by-actor pattern); (d) event-type+time queries (audit
-- search-by-type); (e) outbox_id backfill ordering per ADR-018 D13.
--
-- Naming: idx_* convention (75/75 existing indexes use idx_*); diverges
-- from ADR-026 L60-64 ix_* text per Step 4 cycle 1 absorption.
--
-- Sub-Sprint 1 (S43) ships schema + repo + interface + registry + backfill.
-- Sub-Sprint 2 (S44) wires 6-mapper exemplar family (Org/User/RoleAssignment).
-- Sub-Sprint 2b/c (S44b/c) wires remaining ~47 mapper families.
-- Sub-Sprint 2f (S44f) ships GET /api/admin/audit + AuditLogView.tsx.
-- Sub-Sprint 3 (S45) lands cutover-dependent Phase E tests #1, #3, #4.
-- =========================================================================

CREATE TABLE IF NOT EXISTS audit_projection (
    projection_id            UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    event_id                 UUID         NOT NULL UNIQUE,
    outbox_id                BIGINT       NOT NULL,
    event_type               TEXT         NOT NULL,
    visibility_scope         TEXT         NOT NULL CHECK (visibility_scope IN ('TENANT_TARGETED', 'GLOBAL_TENANT_VISIBLE', 'GLOBAL_ADMIN_ONLY')),
    target_org_id            TEXT         NULL REFERENCES organizations(org_id),
    target_resource_id       TEXT         NULL,
    actor_id                 TEXT         NULL,
    actor_primary_org_id     TEXT         NULL,
    occurred_at              TIMESTAMPTZ  NOT NULL,
    correlation_id           UUID         NULL,
    details                  JSONB        NOT NULL,
    projected_at             TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_target_org_required_when_tenant
        CHECK (
            (visibility_scope = 'TENANT_TARGETED'      AND target_org_id IS NOT NULL) OR
            (visibility_scope IN ('GLOBAL_TENANT_VISIBLE', 'GLOBAL_ADMIN_ONLY'))
        )
);

-- Target-org-scoped queries (LocalAdmin scope-by-target primary path).
CREATE INDEX IF NOT EXISTS idx_audit_projection_target_org_time
    ON audit_projection (target_org_id, occurred_at DESC)
    WHERE target_org_id IS NOT NULL;

-- Global-tenant-visible scans (any-org-admin can see).
CREATE INDEX IF NOT EXISTS idx_audit_projection_global_visible
    ON audit_projection (occurred_at DESC)
    WHERE visibility_scope = 'GLOBAL_TENANT_VISIBLE';

-- Actor-org-scoped queries (LocalAdmin scope-by-actor secondary path per ADR-026 D5).
CREATE INDEX IF NOT EXISTS idx_audit_projection_actor_org_time
    ON audit_projection (actor_primary_org_id, occurred_at DESC)
    WHERE actor_primary_org_id IS NOT NULL;

-- Event-type+time queries (audit search-by-type).
CREATE INDEX IF NOT EXISTS idx_audit_projection_event_type_time
    ON audit_projection (event_type, occurred_at DESC);

-- Backfill ordering per ADR-018 D13 (outbox_id is the canonical ordering column).
CREATE INDEX IF NOT EXISTS idx_audit_projection_outbox_id
    ON audit_projection (outbox_id);

-- Ledger entry for s43-d1 per a0e30ed governance (ADRs project sprint numbers; actual execution at S43).
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s43-d1-audit-projection-table', 'ADR-026 D1: audit_projection table + 5 partial indexes + chk_target_org_required_when_tenant CHECK; Sub-Sprint 1 plumbing per path C event-projection')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S48 / ADR-027 — Reporting-Line Hierarchy (Migration Phase 1)
--   Temporal reporting_lines table complementing ADR-008 org hierarchy.
--   Tree boundary: per MINISTRY/STYRELSE (organisation_id).
--   Relationships: PRIMARY (one per employee) + ACTING (vikarierende leder).
--   Pattern: follows local_agreement_profiles (ADR-017 D1) temporal model.
-- =========================================================================

CREATE TABLE IF NOT EXISTS reporting_lines (
    reporting_line_id   UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL REFERENCES users(user_id),
    manager_id          TEXT        NOT NULL REFERENCES users(user_id),
    organisation_id     TEXT        NOT NULL REFERENCES organizations(org_id),
    relationship        TEXT        NOT NULL DEFAULT 'PRIMARY'
                        CHECK (relationship IN ('PRIMARY', 'ACTING')),
    effective_from      DATE        NOT NULL,
    effective_to        DATE,
    source              TEXT        NOT NULL DEFAULT 'MANUAL'
                        CHECK (source IN ('MANUAL', 'HR_IMPORT')),
    version             BIGINT      NOT NULL DEFAULT 1,
    created_by          TEXT        NOT NULL,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CHECK (employee_id <> manager_id)
);

-- ADR-027 D1 / ADR-017 D1 pattern: at most one active PRIMARY per employee.
CREATE UNIQUE INDEX IF NOT EXISTS uq_reporting_line_active_primary
    ON reporting_lines (employee_id)
    WHERE effective_to IS NULL AND relationship = 'PRIMARY';

-- At most one active ACTING per employee (one acting-manager at a time).
CREATE UNIQUE INDEX IF NOT EXISTS uq_reporting_line_active_acting
    ON reporting_lines (employee_id)
    WHERE effective_to IS NULL AND relationship = 'ACTING';

-- Lookup: "who are my direct reports?" (active lines by manager).
CREATE INDEX IF NOT EXISTS idx_reporting_lines_manager
    ON reporting_lines (manager_id)
    WHERE effective_to IS NULL;

-- Lookup: history for an employee (reverse chronological).
CREATE INDEX IF NOT EXISTS idx_reporting_lines_employee_history
    ON reporting_lines (employee_id, effective_from DESC);

-- Tree-scoped queries (per styrelse/ministry).
CREATE INDEX IF NOT EXISTS idx_reporting_lines_tree_root
    ON reporting_lines (organisation_id)
    WHERE effective_to IS NULL;

-- Audit trail for reporting-line lifecycle events.
CREATE TABLE IF NOT EXISTS reporting_line_audit (
    audit_id            BIGSERIAL   PRIMARY KEY,
    reporting_line_id   UUID        NOT NULL,
    action              TEXT        NOT NULL CHECK (action IN (
        'ASSIGNED', 'SUPERSEDED', 'ACTING_ASSIGNED', 'ACTING_ENDED',
        'BULK_IMPORTED', 'MANAGER_DEACTIVATED'
    )),
    actor_id            TEXT        NOT NULL,
    correlation_id      UUID,
    version_before      BIGINT,
    version_after       BIGINT,
    metadata            JSONB,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_reporting_line_audit_line
    ON reporting_line_audit(reporting_line_id);

-- ── Seed reporting lines (12 PRIMARY + 1 ACTING = 13 rows across the Organisation trees) ──
-- Tree roots have NO reporting line (they are root by absence of a row).
-- organisation_id derivation: nearest MAO or ORGANISATION ancestor (S92 flatten;
-- the STY0x roots below are now ORGANISATION rows — transitional tree machinery,
-- re-pointed not removed, per ADR-035).
INSERT INTO reporting_lines (employee_id, manager_id, organisation_id, relationship, effective_from, source, created_by) VALUES
    -- Tree STY01 (Medarbejder- og Kompetencestyrelsen): root = mgr03
    ('emp001', 'mgr03',  'STY01', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    -- Tree STY02 (Statens IT): root = ladm01
    ('hr01',   'ladm01', 'STY02', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('mgr01',  'ladm01', 'STY02', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp002', 'mgr01',  'STY02', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp005', 'mgr01',  'STY02', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp003', 'ladm01', 'STY02', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp010', 'ladm01', 'STY02', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    -- Tree STY04 (Styrelsen for Arbejdsmarked og Rekruttering): root = hr02
    ('emp006', 'hr02',   'STY04', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp009', 'hr02',   'STY04', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    -- Tree STY05 (Arbejdstilsynet): root = ladm02
    ('mgr02',  'ladm02', 'STY05', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp007', 'mgr02',  'STY05', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    ('emp008', 'ladm02', 'STY05', 'PRIMARY', '2024-01-01', 'MANUAL', 'SYSTEM'),
    -- Trees MIN01/MIN02/STY03: single-person roots (admin01, admin02, emp004) — no lines needed.
    -- ACTING line: emp002 has acting manager ladm01 (simulating mgr01 on vacation)
    ('emp002', 'ladm01', 'STY02', 'ACTING',  '2024-06-01', 'MANUAL', 'SYSTEM')
ON CONFLICT DO NOTHING;

-- Ledger entry for S48
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s48-d1-reporting-lines-table', 'ADR-027 D1: reporting_lines + reporting_line_audit tables, 5 indexes (2 partial-unique + 3 lookup), 13 seed rows (12 PRIMARY + 1 ACTING)')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S49 / ADR-027 Phase 2+3 — Approval routing columns on approval_periods
--   designated_approver_id: who SHOULD have approved (per reporting line)
--   approval_method: how the approver was determined
-- =========================================================================

ALTER TABLE approval_periods ADD COLUMN IF NOT EXISTS designated_approver_id TEXT;
-- S105 / ADR-038 D4 (Enhedsspor Phase 2) — the secondary unit-leader approval path adds two audit
-- classifications: UNIT_LEADER (a designated leader of the employee's OWN unit approved) and
-- UNIT_LEADER_VIKAR (an active vikar of such a leader approved). They record the unit-leader
-- authority honestly instead of the misleading ORG_SCOPE_FALLBACK (which is HR/Admin scope). The
-- existing DESIGNATED_MANAGER / ACTING_MANAGER (edge) + ORG_SCOPE_FALLBACK (HR/Admin) classifications
-- are unchanged. Greenfield reseed (ADR-038 D9) — the inline CHECK applies on a fresh DB.
ALTER TABLE approval_periods ADD COLUMN IF NOT EXISTS approval_method TEXT DEFAULT 'PRE_REPORTING_LINE'
    CHECK (approval_method IN ('DESIGNATED_MANAGER', 'ORG_SCOPE_FALLBACK', 'ACTING_MANAGER', 'PRE_REPORTING_LINE', 'UNIT_LEADER', 'UNIT_LEADER_VIKAR'));

-- S105 / ADR-038 D4 (Step-7a BLOCKER) — LEGACY-DB guard: when `approval_method` ALREADY exists, the
-- `ADD COLUMN IF NOT EXISTS` above is SKIPPED, leaving the pre-S105 CHECK that REJECTS the new
-- `UNIT_LEADER` / `UNIT_LEADER_VIKAR` values → the unit-leader approve/reject would fail at the status
-- UPDATE. Drop the auto-named column CHECK (if present) + re-add the full set. Idempotent on a fresh DB
-- (the inline CHECK above created the same-named constraint; this drops+re-adds it identically).
DO $$
BEGIN
    ALTER TABLE approval_periods DROP CONSTRAINT IF EXISTS approval_periods_approval_method_check;
    ALTER TABLE approval_periods ADD CONSTRAINT approval_periods_approval_method_check
        CHECK (approval_method IN ('DESIGNATED_MANAGER', 'ORG_SCOPE_FALLBACK', 'ACTING_MANAGER', 'PRE_REPORTING_LINE', 'UNIT_LEADER', 'UNIT_LEADER_VIKAR'));
END $$;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s49-d1-approval-routing-columns', 'ADR-027 Phase 3: designated_approver_id + approval_method on approval_periods; existing rows get PRE_REPORTING_LINE default')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S50 / ADR-027 Phase 4 — Enforcement Toggle  [RETIRED in S94 / ADR-035 OQ6]
--   The per-tree enforcement toggle (reporting_line_tree_settings) and the
--   approval_periods.explicit_fallback_confirmation column were REMOVED when the
--   flat-authority model (CanApprove = edge OR HR/Admin-over-emp-Org) retired
--   REQUIRED-mode end-to-end. approval_method / designated_approver_id (the S49
--   audit columns above) are KEPT — ORG_SCOPE_FALLBACK stays a valid classification.
--   Greenfield reseed: no migration; the objects are simply gone from init.sql.
-- =========================================================================

-- =========================================================================
-- S51 — Self-Service Acting-Manager Delegation
--   scheduled_expiry: auto-close ACTING lines when delegation expires.
--   source constraint expanded: SELF_DELEGATION for manager-initiated delegation.
-- =========================================================================

ALTER TABLE reporting_lines ADD COLUMN IF NOT EXISTS scheduled_expiry DATE;
ALTER TABLE reporting_lines DROP CONSTRAINT IF EXISTS reporting_lines_source_check;
ALTER TABLE reporting_lines ADD CONSTRAINT reporting_lines_source_check
    CHECK (source IN ('MANUAL', 'HR_IMPORT', 'SELF_DELEGATION'));

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s51-d1-delegation-schema', 'ADR-027 S51: scheduled_expiry column + SELF_DELEGATION source on reporting_lines')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- ── S52 seed data for S49-S51 features ──

-- S94 / ADR-035 OQ6: the STY02 REQUIRED-mode enforcement seed was REMOVED with the
-- reporting_line_tree_settings table (the flat-authority model has no enforcement toggle).

-- Self-delegation example: mgr01 (Gitte Holm) delegated to ladm01 (Christine Dahl)
-- for vacation until 2026-07-01. Creates ACTING lines for mgr01's PRIMARY reports
-- (emp002, emp005) with scheduled_expiry.
-- Note: emp002 already has a MANUAL ACTING line to ladm01 — skip (admin takes precedence).
-- emp005 gets the SELF_DELEGATION ACTING line.
INSERT INTO reporting_lines (employee_id, manager_id, organisation_id, relationship, effective_from, source, created_by, scheduled_expiry)
VALUES ('emp005', 'ladm01', 'STY02', 'ACTING', '2026-06-01', 'SELF_DELEGATION', 'mgr01', '2026-07-01')
ON CONFLICT DO NOTHING;

-- =========================================================================
-- S59 / ADR-029 — Per-employee entitlement eligibility (child-sick) store.
--   6th application of the established versioned-config/dating pattern (S29
--   wage_type_mappings, S30 entitlement_configs, S31 employee_profiles,
--   S34 user_agreement_codes, S40 role_config_overrides). Surrogate UUID PK
--   + effective_from / effective_to / partial-unique "live" index / history-
--   unique index / version — matching employee_profiles (L480-501) so dated
--   reads are deterministic (ADR-019/ADR-020) and the non-overlap invariant
--   is enforced by the DB, not the application.
--
-- Eligibility is keyed by (employee_id, entitlement_type). The STORAGE is
-- generic (any entitlement_type string) per the refinement; the write API,
-- admin UI, and enforcement are restricted to CHILD_SICK this sprint
-- (SENIOR_DAY is fully age-derived via DOB and is NEVER stored here — see
-- the users.birth_date block below and ADR-029). No entitlement_type CHECK
-- constraint at the DB layer by design — the scope guard lives at the
-- endpoint (TASK-5906), mirroring how role_config_overrides keeps category
-- validation out of the schema.
--
-- Default = ineligible / absent-row = ineligible (opt-in, refinement R1):
-- the repository resolves a missing row to ineligible, so NO production
-- backfill / seed of CHILD_SICK rows is required (pre-prod reseed). The
-- actor is captured in the audit row (actor_id/actor_role), matching the
-- employee_profiles precedent which carries no created_by on the live row.
-- =========================================================================
CREATE TABLE IF NOT EXISTS employee_entitlement_eligibility (
    id                  UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    employee_id         TEXT        NOT NULL REFERENCES users(user_id),
    entitlement_type    TEXT        NOT NULL,
    eligible            BOOLEAN     NOT NULL,
    effective_from      DATE        NOT NULL DEFAULT '0001-01-01',
    effective_to        DATE        NULL,
    version             BIGINT      NOT NULL DEFAULT 1,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Partial-unique "live" index: at most one open (effective_to IS NULL) row
-- per (employee_id, entitlement_type) — the non-overlap invariant for dated
-- reads (ADR-019/020). Mirrors idx_employee_profiles_live (L494-496).
CREATE UNIQUE INDEX IF NOT EXISTS idx_employee_entitlement_eligibility_live
    ON employee_entitlement_eligibility (employee_id, entitlement_type)
    WHERE effective_to IS NULL;

-- History-unique index: at most one row per (employee_id, entitlement_type,
-- effective_from) — supports supersession INSERTs at distinct effective_from
-- values. Mirrors idx_employee_profiles_history (L500-501).
CREATE UNIQUE INDEX IF NOT EXISTS idx_employee_entitlement_eligibility_history
    ON employee_entitlement_eligibility (employee_id, entitlement_type, effective_from);

-- employee_entitlement_eligibility_audit — mirrors employee_profile_audit
-- shape (L510-522): JSONB previous_data/new_data row snapshots,
-- version_before/version_after, actor_id/actor_role, and the full 4-value
-- action CHECK up-front (S59 emits CREATED/UPDATED; SUPERSEDED/DELETED
-- reserved for the dated-history path without a future schema change). No FK
-- on the eligibility id because supersession creates FK-invalidating
-- histories (same rationale as employee_profile_audit).
CREATE TABLE IF NOT EXISTS employee_entitlement_eligibility_audit (
    audit_id        BIGSERIAL    PRIMARY KEY,
    eligibility_id  UUID         NOT NULL,
    employee_id     TEXT         NOT NULL,
    action          TEXT         NOT NULL CHECK (action IN ('CREATED','UPDATED','DELETED','SUPERSEDED')),
    previous_data   JSONB        NULL,
    new_data        JSONB        NULL,
    version_before  BIGINT       NULL,
    version_after   BIGINT       NULL,
    actor_id        TEXT         NOT NULL,
    actor_role      TEXT         NOT NULL,
    timestamp       TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_employee_entitlement_eligibility_audit_eligibility_id
    ON employee_entitlement_eligibility_audit (eligibility_id);
CREATE INDEX IF NOT EXISTS idx_employee_entitlement_eligibility_audit_employee_id
    ON employee_entitlement_eligibility_audit (employee_id);

-- =========================================================================
-- S59 / ADR-029 (amends ADR-025 D3) — users.birth_date (DOB).
--   Real (no longer placeholder) GDPR-sensitive PII column on the person
--   record. Senior-day eligibility is derived = age-as-of(absence.Date) >=
--   config.MinAge(62); the Backend computes the integer age and passes it to
--   the rule engine — DOB itself never crosses the rule-engine boundary.
--   birth_date is NULLABLE (unknown DOB ⇒ fail-closed for SENIOR_DAY,
--   enforced in the Backend/rule-engine, not the schema). RBAC: never
--   exposed to non-HR / Employee payloads / JWT / export (TASK-5909).
--   Erasure (Article 17): DOB NULL-out ships WITH ADR-025 D3, NOT this
--   sprint — explicitly deferred-with-D3 (named compliance gap, ADR-029).
--
-- Audit: users_audit (L612-623) stores full-row JSONB snapshots in
-- previous_data/new_data — it does NOT use an explicit per-column list, so
-- birth_date is captured automatically with no audit-table change required
-- (the /api/admin/users write path serialises the whole row, incl.
-- birth_date, into new_data). Confirmed: no users_audit extension needed.
--
-- ADD COLUMN IF NOT EXISTS at file scope (idempotent, mirrors the S49/S50/
-- S51 ALTER precedent) carries the column onto legacy databases that the
-- base `CREATE TABLE IF NOT EXISTS users` (L456) skips.
-- =========================================================================
ALTER TABLE users ADD COLUMN IF NOT EXISTS birth_date DATE NULL;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s59-d1-entitlement-eligibility-and-dob', 'ADR-029: employee_entitlement_eligibility + _audit (per-employee CHILD_SICK eligibility, dated/versioned/ADR-026-audited) + users.birth_date DOB column (ADR-025 D3 amend; erasure deferred). No production seed (opt-in, absent-row=ineligible); no SENIOR_DAY eligibility row (age-derived).')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S60 / ADR-030 — users.employment_start_date (HR-managed hire date).
--   Pro-rates monthly vacation accrual (samtidighedsferie) for mid-ferieår
--   hires: earned-to-date + still-accruable compute from
--   max(ferieårStart, employmentStart). It is an explicit, NON-dated pure
--   input to the rule engine's earnedToDate() (never read ambiently); an HR
--   correction fixes a wrong fact and re-derives uniformly across all dates
--   (NOT a versioned/bitemporal policy change — see ADR-030).
--   employment_start_date is NULLABLE: unknown hire date ⇒ full-ferieår
--   fallback (NOT fail-closed — a missing hire date must not wrongly DENY
--   already-earned vacation; opposite polarity from birth_date, which gates
--   eligibility). RBAC: never exposed to non-HR / Employee payloads / JWT /
--   export (TASK-6006/6008).
--
-- Audit: users_audit (L612-623) stores full-row JSONB snapshots in
-- previous_data/new_data — it uses NO explicit per-column list, so
-- employment_start_date is captured automatically with no audit-table change
-- required (the /api/admin/users write path serialises the whole row, incl.
-- employment_start_date, into new_data). Confirmed: no users_audit extension
-- needed (same as the S59 birth_date precedent).
--
-- ADD COLUMN IF NOT EXISTS at file scope (idempotent, mirrors the S59
-- birth_date ALTER) carries the column onto legacy databases that the base
-- `CREATE TABLE IF NOT EXISTS users` (L456) skips.
-- =========================================================================
ALTER TABLE users ADD COLUMN IF NOT EXISTS employment_start_date DATE NULL;

-- S60 / ADR-030 — activate MONTHLY_ACCRUAL on EXISTING/legacy databases too.
-- The entitlement_configs seed above uses ON CONFLICT (...) DO NOTHING, so on a
-- non-fresh DB the pre-existing IMMEDIATE VACATION/SPECIAL_HOLIDAY rows would
-- never flip and monthly accrual would activate only on fresh bootstrap (Step-7a
-- Codex BLOCKER). This idempotent UPDATE flips every IMMEDIATE VACATION/
-- SPECIAL_HOLIDAY row to MONTHLY_ACCRUAL — across all agreement codes and any
-- history rows — so the whole (entitlement_type, agreement_code, ok_version)
-- family agrees on accrual_model (preserves the ADR-021 D5 invariant; no new row).
UPDATE entitlement_configs
   SET accrual_model = 'MONTHLY_ACCRUAL'
 WHERE entitlement_type IN ('VACATION', 'SPECIAL_HOLIDAY')
   AND accrual_model = 'IMMEDIATE';

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s60-d1-monthly-accrual-and-employment-start', 'ADR-030: activate MONTHLY_ACCRUAL for VACATION + SPECIAL_HOLIDAY 0001-01-01 sentinels across all 5 agreement codes (AC/HK/PROSA/AC_RESEARCH/AC_TEACHING) via sentinel reseed (NOT supersession — preserves ADR-021 D5 invariant); CARE_DAY/CHILD_SICK/SENIOR_DAY stay IMMEDIATE. Adds users.employment_start_date (HR-managed hire date, nullable, full-ferieår fallback; pure non-dated input to earnedToDate; users_audit JSONB snapshot captures it, no audit change). Payroll consequences (§8/§7) out of scope.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- S63 / ADR-031 — flat vacation day-count on EXISTING/legacy databases too.
-- The entitlement_configs seed above uses ON CONFLICT (...) DO NOTHING, so on a
-- non-fresh DB the pre-existing pro_rate_by_part_time=true VACATION/SPECIAL_HOLIDAY
-- rows would never flip (S60 precedent). Type-keyed (NOT agreement-code-keyed) so it
-- also covers the AC_RESEARCH/AC_TEACHING variant rows that exist ONLY in this seed
-- (DefaultEntitlementConfigs emits AC/HK/PROSA only) — and any history rows, so the
-- whole (entitlement_type, agreement_code, ok_version) family agrees (ADR-021 D5;
-- no new row). Day-count is fraction-independent per Ferieloven §5 stk.1; part-time
-- affects consumption (§6 stk.2 — deferred to S64, launch-blocking) and monetary
-- value only. Classified bug-with-no-past-impact (ADR-024 D3): pre-launch, no past
-- periods, no recompute.
UPDATE entitlement_configs
   SET pro_rate_by_part_time = false
 WHERE entitlement_type IN ('VACATION', 'SPECIAL_HOLIDAY')
   AND pro_rate_by_part_time = true;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s63-adr031-flat-vacation-daycount', 'ADR-031: vacation day-count is part-time-fraction-independent (Ferieloven §5) — pro_rate_by_part_time=false for all VACATION + SPECIAL_HOLIDAY rows across all 5 agreement codes (AC/HK/PROSA/AC_RESEARCH/AC_TEACHING) + both OK versions, sentinel reseed + type-keyed idempotent UPDATE (S60 pattern). Supersedes ADR-030 D8 premise; §6 stk.2 consumption deferred to S64 (launch-blocking). IMMEDIATE types unchanged.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- S80 / TASK-8001 (ADR-033 Slice 2, R1/R9 — D11 model correction) — SPECIAL_HOLIDAY accrual is
-- CALENDAR-year (1 Jan–31 Dec, Cirkulære 021-24 §12), NOT the Sep–Aug ferieår. The seed above uses
-- ON CONFLICT (...) DO NOTHING, so on a non-fresh DB the pre-existing reset_month=9 SPECIAL_HOLIDAY
-- rows would never flip (the S60/S63 precedent). Type-keyed (NOT agreement-code-keyed) so it also
-- covers the AC_RESEARCH/AC_TEACHING variant rows that exist ONLY in this seed (DefaultEntitlementConfigs
-- emits AC/HK/PROSA only) — and any history rows — so the whole (entitlement_type, agreement_code,
-- ok_version) family agrees on the calendar geometry (ADR-021 D5; no new effective_from row). The
-- §12 stk.2 taking window (1 May Y+1–30 Apr Y+2) + 30-Apr-(Y+2) settlement boundary are LAYERED by
-- the shared EntitlementPeriodResolver in application code (not expressible by raw reset_month, so
-- not a DB concern). Pre-launch reseed (owner OQ-3): no production data, so no past periods to
-- recompute; SPECIAL_HOLIDAY balances are re-derived from the corrected geometry by the live
-- Skema/Balance read paths (ADR-024 D3 bug-with-no-past-impact). The VACATION-only
-- entitlement_configs_vacation_reset_month CHECK does NOT constrain SPECIAL_HOLIDAY, so this UPDATE
-- never trips a constraint. Idempotent via the WHERE reset_month = 9 predicate + the
-- schema_migrations ledger short-circuit.
UPDATE entitlement_configs
   SET reset_month = 1,
       description = 'Særlige feriedage – 5 dage'
 WHERE entitlement_type = 'SPECIAL_HOLIDAY'
   AND reset_month = 9;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s80-adr033-special-holiday-calendar-accrual', 'ADR-033 Slice 2 / D11: SPECIAL_HOLIDAY (særlige feriedage) accrual corrected from the statutory Sep–Aug ferieår (reset_month=9) to the CALENDAR year (reset_month=1, Cirkulære 021-24 §12). Type-keyed idempotent UPDATE across all agreement codes + OK versions (S60/S63 sentinel-reseed pattern; no new effective_from row, preserves ADR-021 D5). The §12 stk.2 taking window (1 May Y+1–30 Apr Y+2) + 30-Apr-(Y+2) godtgørelse settlement boundary are layered by the shared EntitlementPeriodResolver in application code (the accrual year ≠ the taking-window year — a third geometry not expressible by raw reset_month). Pre-launch reseed (owner OQ-3): no production data, no past-period recompute; balances re-derived by the live read paths. The VACATION-only reset_month=9 CHECK does not constrain SPECIAL_HOLIDAY. Settlement close (godtgørelse) is TASK-8002; the staged payout line is TASK-8003.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S66 / ADR-032 D2 — absences_projection.feriedage on EXISTING/legacy DBs.
--   The base `CREATE TABLE IF NOT EXISTS absences_projection` (L1531) is a
--   no-op on a non-fresh DB, so the new column must be added post-hoc with
--   ADD COLUMN IF NOT EXISTS (idempotent; mirrors the S59/S60 users-column
--   ALTER precedent). feriedage is the authoritative per-absence consumption
--   record (the dated per-day-norm day-equivalent computed at booking, D1).
--   Legacy rows predate the payload field, so they are backfilled ONCE to the
--   convention in force when they were written — hours / 7.4 (flat StandardDay
--   hours), rounded 4dp — matching ProjectionBackfillService's null-payload
--   materialization so a from-events rebuild is byte-identical to the upgraded
--   table. Recorded once, never silently revalued (revaluation is D4-event-
--   driven only). The UPDATE is idempotent via `WHERE feriedage IS NULL`:
--   re-running touches no already-valued row (live post-S66 writes always
--   supply feriedage, so they are never NULL and never overwritten here).
-- =========================================================================
ALTER TABLE absences_projection ADD COLUMN IF NOT EXISTS feriedage NUMERIC(8,4);

UPDATE absences_projection
   SET feriedage = ROUND(hours / 7.4, 4)
 WHERE feriedage IS NULL;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s66-adr032-absences-feriedage', 'ADR-032 D2: absences_projection.feriedage NUMERIC(8,4) NULL — authoritative per-absence consumption record (dated per-day-norm day-equivalent computed at booking, D1). ADD COLUMN IF NOT EXISTS for legacy DBs + idempotent backfill of NULL rows to hours/7.4 rounded 4dp (the pre-S66 convention; matches ProjectionBackfillService null-payload materialization for replay parity). Recorded once; revaluation is D4-event-driven (EntitlementBalanceRevalued).')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S145 / TASK-14500 (A0 + A7) — "a Skema save replaces the cell" and "a calculation
-- records what it was fed": the supersession columns, their rule and the manifest slot.
--
-- WHY (plain language): until S145 every re-save of a Skema cell stored a SECOND row and
-- every server-side total counted both (QUAL-192/193/194), and a stored calculation
-- (segment manifest) recorded how the month was cut up but not what it was fed, so a
-- replay could not prove it re-ran the same thing. This segment lands, on every path:
--   * source + superseded_by_outbox_id on time_entries_projection and absences_projection,
--     with the named CHECK <table>_source_check ('SKEMA' | 'TIME_POST');
--   * ux_time_entries_proj_current_skema_cell / ux_absences_proj_current_skema_cell: a
--     PARTIAL UNIQUE INDEX (a rule that allows one row per key, but only among the rows a
--     condition selects) that lets the database hold at most ONE CURRENT Skema row per
--     cell. A row written by POST /api/time-entries has source 'TIME_POST', is outside the
--     condition, and stays additive;
--   * segment_manifests.plan_inputs_jsonb, the frozen inputs of the calculation (ADR-016
--     D10, R29).
-- Nothing behaves differently yet: every new column is defaulted or nullable and the
-- readers and writers are changed in later S145 tasks.
--
-- SHAPE — an existing table, so the guarded ALTERs are the additive migration and the DO
-- block records only the ledger key:
--   * greenfield first apply — the base CREATE TABLEs above already carry the columns and
--     the CHECK, so the ADD COLUMNs are no-ops, the CHECK is dropped and re-added, and
--     the indexes land;
--   * legacy / rerun database — the base CREATE TABLE IF NOT EXISTS is a no-op there (the
--     segment_manifests and projection tables already exist without the new members), so
--     this segment is the ONLY thing that reaches them;
--   * any re-apply — IF NOT EXISTS, the guarded DROP-then-ADD (S122 idiom) and
--     ON CONFLICT DO NOTHING short-circuit.
--
-- WHY THE INDEXES ARE HERE AND NOT BESIDE THE BASE CREATE TABLEs: an index whose WHERE
-- clause names `source` fails with "column does not exist" on a legacy database, because
-- the base CREATE TABLE is skipped there and this segment sits further down the file. Here
-- they run after the ADD COLUMNs, so they are correct on all three paths, and they appear
-- once (not twice) in docs/generated/db-schema.md.
--
-- WHY THE INDEXES CAN NOT FAIL TO BUILD: every pre-existing row takes the DEFAULT
-- 'TIME_POST' (R28/N4), so the index condition selects no legacy row.
--
-- WHY THE TIME-ENTRIES INDEX IS "NULLS NOT DISTINCT": a Skema entry cell is meant to carry a
-- task id (the request's ProjectCode is `required`, and it becomes TaskId), but `required`
-- only demands that the key is present, so an explicit JSON null still arrives as a NULL
-- task_id, and a plain unique index treats NULLs as distinct (it would allow two current rows
-- for one day). NULLS NOT DISTINCT makes them collide. The Skema save is also to refuse a
-- null or empty project code (S145 TASK-14507); this index is the schema backstop. The
-- absence index needs no such clause: absence_type is NOT NULL. Postgres is 16, which
-- supports the clause (15+).
--
-- By the reseed ruling (2026-09-28, ADR-038 D9) no pre-S145 database holding real rows
-- exists: pre-S145 databases are reseeded, not upgraded, and no backfill is written on
-- purpose.
--
-- The S145-HOURS-SUPERSESSION-AND-PLAN-INPUTS-SEGMENT markers bound everything S145 adds
-- here, so the segment can be read and diffed as one unit — keep the marker lines intact and
-- keep all S145 DDL between them. Unlike the earlier segments (S71-S73, S136-S138), no S145
-- test replays this segment alone against a reconstructed pre-S145 schema. What exercises it:
--   * the greenfield double-apply (BackdateWorklistMigrationTests.
--     Migration_S138_Greenfield_FullInitSql_DoubleApply_TablePresent applies the full
--     init.sql twice, so every statement here must be idempotent);
--   * the Docker suites that apply the full init.sql over a harness that already holds some
--     of these tables (for example EmployeeProfileMarqueeTests, whose 4-table harness already
--     has segment_manifests): there the base CREATE TABLE is a no-op and this segment is the
--     only thing that reaches the table.
-- The segment sits after the S66 block and outside every other marker pair.
-- =========================================================================
-- S145-HOURS-SUPERSESSION-AND-PLAN-INPUTS-SEGMENT-BEGIN
ALTER TABLE time_entries_projection
    ADD COLUMN IF NOT EXISTS source TEXT NOT NULL DEFAULT 'TIME_POST';
ALTER TABLE time_entries_projection
    ADD COLUMN IF NOT EXISTS superseded_by_outbox_id BIGINT NULL;

ALTER TABLE absences_projection
    ADD COLUMN IF NOT EXISTS source TEXT NOT NULL DEFAULT 'TIME_POST';
ALTER TABLE absences_projection
    ADD COLUMN IF NOT EXISTS superseded_by_outbox_id BIGINT NULL;

ALTER TABLE segment_manifests
    ADD COLUMN IF NOT EXISTS plan_inputs_jsonb JSONB NULL;

-- The closed two-value vocabulary, as a named CHECK in the S122 guarded DROP-then-ADD form
-- so it reaches a legacy / rerun database where the base CREATE TABLE was skipped.
ALTER TABLE time_entries_projection
    DROP CONSTRAINT IF EXISTS time_entries_projection_source_check;
ALTER TABLE time_entries_projection
    ADD CONSTRAINT time_entries_projection_source_check
    CHECK (source IN ('SKEMA', 'TIME_POST'));

ALTER TABLE absences_projection
    DROP CONSTRAINT IF EXISTS absences_projection_source_check;
ALTER TABLE absences_projection
    ADD CONSTRAINT absences_projection_source_check
    CHECK (source IN ('SKEMA', 'TIME_POST'));

-- Exactly one CURRENT row per Skema cell, enforced by the schema. Writes are already
-- serialized per employee (EmployeeConsumptionLock) and a save marks the old row superseded
-- before inserting the new one, so this index is the backstop, not the mechanism.
-- NULLS NOT DISTINCT (Postgres 15+; this project runs 16): a plain unique index treats NULLs as
-- distinct, and a request with an explicit JSON "projectCode": null passes `required string` and
-- becomes a NULL task_id, so two current rows for one day would otherwise both be allowed.
CREATE UNIQUE INDEX IF NOT EXISTS ux_time_entries_proj_current_skema_cell
    ON time_entries_projection (employee_id, date, task_id) NULLS NOT DISTINCT
    WHERE source = 'SKEMA' AND superseded_by_outbox_id IS NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ux_absences_proj_current_skema_cell
    ON absences_projection (employee_id, date, absence_type)
    WHERE source = 'SKEMA' AND superseded_by_outbox_id IS NULL;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s145-hours-supersession-plan-inputs', 'S145/TASK-14500 (A0, A7): time_entries_projection and absences_projection gain source TEXT NOT NULL DEFAULT ''TIME_POST'' (named CHECK <table>_source_check: SKEMA or TIME_POST) and superseded_by_outbox_id BIGINT NULL, plus the partial unique indexes ux_time_entries_proj_current_skema_cell and ux_absences_proj_current_skema_cell that hold at most one CURRENT Skema row per cell (a Skema save replaces the cell; POST /api/time-entries rows stay additive). segment_manifests gains plan_inputs_jsonb JSONB NULL, the frozen inputs of a calculation for replay (ADR-016 D10); a manifest without them is refused at replay. No schema consumer changes behaviour in this task; the readers and writers follow in later S145 tasks. Every existing row takes the TIME_POST default, so the indexes select no legacy row and nothing is backfilled; pre-S145 databases are reseeded, not upgraded.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;
-- S145-HOURS-SUPERSESSION-AND-PLAN-INPUTS-SEGMENT-END

-- =========================================================================
-- SPRINT 68 / ADR-033 — Vacation Settlement (slice 1a)
--   Greenfield schema for the year-end / termination vacation-settlement
--   identity + state machine (D5), the §21 written transfer-agreement record
--   (D8), and their two append-only audit tables (ADR-019 D8 version-transition
--   shape). No production data exists; these tables are brand-new in S68 so the
--   version-transition + paired-nullability columns are baked directly into the
--   base CREATE (no S25-style follow-up ALTER). The snapshot jsonb is opaque to
--   the DB (TASK-6802 owns its shape). FK employee_id → users(user_id) (TEXT)
--   matches every existing employee-keyed table (employee_profiles L482,
--   user_agreement_codes L547). version is the ADR-019 If-Match row-version.
-- =========================================================================

-- vacation_settlements — settlement identity + state machine (ADR-033 D5).
-- Composite PK (employee_id, entitlement_type, entitlement_year, sequence) so
-- reversal histories coexist (REVERSED predecessors stay alongside the new
-- ACTIVE sequence). The partial-unique index below enforces exactly-one
-- non-REVERSED row per (employee, type, year) — the ADR-018 D8 live-row pattern
-- (mirrors idx_employee_profiles_live / idx_user_agreement_codes_live, here
-- discriminated on settlement_state rather than effective_to IS NULL).
CREATE TABLE IF NOT EXISTS vacation_settlements (
    employee_id             TEXT          NOT NULL REFERENCES users(user_id),
    entitlement_type        TEXT          NOT NULL,
    entitlement_year        INT           NOT NULL,
    sequence                INT           NOT NULL,
    settlement_state        TEXT          NOT NULL CHECK (settlement_state IN ('PENDING_REVIEW', 'SETTLED', 'REVERSED')),
    trigger                 TEXT          NOT NULL CHECK (trigger IN ('YEAR_END', 'TERMINATION')),
    snapshot                JSONB         NOT NULL,
    transfer_days           NUMERIC(6,2)  NOT NULL DEFAULT 0,
    payout_days             NUMERIC(6,2)  NOT NULL DEFAULT 0,
    forfeit_days            NUMERIC(6,2)  NOT NULL DEFAULT 0,
    -- S79 slice 4 (SPRINT-79 R4): the §22 feriehindring bucket — days RESCUED
    -- from the §34 forfeiture bucket (forfeit_days) and transferred into the next
    -- entitlement year. Separately-capped from §21 (≤4 weeks / 20 days). The
    -- resolve handler computes forfeit_days := forfeit_days - impeded, so this
    -- bucket and forfeit_days net the original §34 remainder. feriehindring_reason
    -- is the durable impediment rationale (queryable mirror; the
    -- FeriehindringTransferred event field is the primary home). Both non-null/
    -- positive only under review_disposition = 'FERIEHINDRING' (paired CHECK below).
    feriehindring_transfer_days NUMERIC(6,2) NOT NULL DEFAULT 0,
    feriehindring_reason    TEXT          NULL,
    payout_reconciled_at    TIMESTAMPTZ   NULL,
    payout_reconciled_by    TEXT          NULL,
    -- review_disposition value set + state coupling live in the NAMED table
    -- constraints below (S71 slice 3b widened them; the named form is shared by
    -- the greenfield CREATE and the 's71-slice3b-termination-emission-schema'
    -- legacy block near EOF so both paths converge on identical constraint names).
    review_disposition      TEXT          NULL,
    -- S71 slice 3b (SPRINT-71 R5): the §7 modregning / waiver resolved claim
    -- quantity, recorded in its OWN column so a §7-deducted or waived termination
    -- claim never reads as §34 forfeiture (forfeit_days). Non-null exactly when
    -- review_disposition is MODREGNING/WAIVED (paired CHECK below).
    claim_disposition_days  NUMERIC(6,2)  NULL,
    -- S71 slice 3b (SPRINT-71 R3): durable bare-reversal not-due marker. TRUE only
    -- on a REVERSED row (CHECK below). The SettlementCloseService Step-B anti-join
    -- treats a tuple holding a marker row as not-due, so a bare-reversed tuple is
    -- never re-enumerated. NO 3b operation clears the marker (bare reversal is
    -- TERMINAL in 3b; marker-clearing + the g+1 revival are the REHIRE/recovery
    -- follow-up's first obligation).
    bare_reversal_not_due   BOOLEAN       NOT NULL DEFAULT FALSE,
    version                 BIGINT        NOT NULL DEFAULT 1,
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    updated_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    PRIMARY KEY (employee_id, entitlement_type, entitlement_year, sequence),
    CONSTRAINT vacation_settlements_payout_reconciled_paired CHECK (
        (payout_reconciled_at IS NULL AND payout_reconciled_by IS NULL)
        OR (payout_reconciled_at IS NOT NULL AND payout_reconciled_by IS NOT NULL)
    ),
    -- Step-7a Codex W4 — DB-level integrity floors (defence-in-depth; the service/endpoint
    -- already clamp, but a malformed direct write must not produce a legally-impossible row).
    -- Bucket day-counts are never negative (a settlement disposes a non-negative remainder).
    -- S79 slice 4: feriehindring_transfer_days >= 0 is the defence-in-depth that
    -- rejects an over-rescue — the resolve handler computes forfeit_days :=
    -- forfeit_days - impeded, so a negative residual (impeded > the §34 remainder)
    -- is forbidden here AND by forfeit_days >= 0. (NO feriehindring_transfer_days <=
    -- forfeit_days CHECK — that would wrongly reject a FULL rescue, where the rescued
    -- days move out of forfeit_days entirely.)
    CONSTRAINT vacation_settlements_nonneg_buckets CHECK (
        transfer_days >= 0 AND payout_days >= 0 AND forfeit_days >= 0
        AND feriehindring_transfer_days >= 0
    ),
    -- sequence/version are 1-based counters (first settlement = sequence 1, version 1).
    CONSTRAINT vacation_settlements_positive_counters CHECK (sequence >= 1 AND version >= 1),
    -- Disposition value set (S71 slice 3b R5 widened the S68 FORFEIT/DEFER pair with
    -- MODREGNING — §7 stk.1 deduct-in-full — and WAIVED — waive-in-full; S79 slice 4
    -- adds FERIEHINDRING — §22 impediment rescue from forfeiture). NAMED (not an
    -- inline column CHECK) so the legacy DROP/re-ADD path converges on the same name.
    CONSTRAINT vacation_settlements_review_disposition CHECK (
        review_disposition IS NULL
        OR review_disposition IN ('FORFEIT', 'DEFER', 'MODREGNING', 'WAIVED', 'FERIEHINDRING')
    ),
    -- State/disposition coupling: a DEFER outcome (suspected §22-feriehindring) leaves the row
    -- PENDING_REVIEW pending resolution — S79 slice 4 resolves it to FERIEHINDRING (rescue) or
    -- FORFEIT (§34) — BUT a DEFER-marked row may be REVERSED with its DEFER history PRESERVED
    -- (S71 slice 3b R5: reversal never destroys the marker), so DEFER admits PENDING_REVIEW or
    -- REVERSED while DEFER+SETTLED stays impossible.
    -- FORFEIT/MODREGNING/WAIVED/FERIEHINDRING each RESOLVED the review, so none can
    -- coexist with PENDING_REVIEW (they ride SETTLED, and survive on REVERSED rows
    -- for history). S79 slice 4: FERIEHINDRING resolves a deferred §22 impediment, so
    -- it sits with the resolved group — admitted on SETTLED, valid if later REVERSED.
    CONSTRAINT vacation_settlements_disposition_state CHECK (
        review_disposition IS NULL
        OR (review_disposition = 'DEFER' AND settlement_state IN ('PENDING_REVIEW', 'REVERSED'))
        OR (review_disposition IN ('FORFEIT', 'MODREGNING', 'WAIVED', 'FERIEHINDRING') AND settlement_state <> 'PENDING_REVIEW')
    ),
    -- S71 slice 3b (R3): the bare-reversal marker is meaningful only on a REVERSED row.
    CONSTRAINT vacation_settlements_bare_reversal_reversed_only CHECK (
        bare_reversal_not_due = FALSE OR settlement_state = 'REVERSED'
    ),
    -- S71 slice 3b (R5): the resolved claim quantity is a non-negative day-count …
    CONSTRAINT vacation_settlements_claim_disposition_nonneg CHECK (
        claim_disposition_days IS NULL OR claim_disposition_days >= 0
    ),
    -- … and is recorded EXACTLY when the disposition is MODREGNING/WAIVED (bidirectional:
    -- a §7/waived claim without its quantity would lose the legal record — the quantity
    -- must live HERE, never in forfeit_days; and a quantity without a claim disposition
    -- is meaningless). The IS NOT NULL guard keeps the comparison NULL-safe.
    CONSTRAINT vacation_settlements_claim_disposition_paired CHECK (
        (claim_disposition_days IS NOT NULL)
        = (review_disposition IS NOT NULL AND review_disposition IN ('MODREGNING', 'WAIVED'))
    ),
    -- S79 slice 4 (R4/R5): the §22 reason is recorded EXACTLY when the disposition
    -- is FERIEHINDRING (bidirectional, mirroring claim_disposition_paired: a
    -- FERIEHINDRING row MUST carry its impediment rationale — the durable audit
    -- record — and a reason without a FERIEHINDRING disposition is meaningless).
    -- The day-count is a one-way guard: a positive feriehindring_transfer_days is
    -- permitted ONLY under FERIEHINDRING (a FERIEHINDRING row MAY rescue 0 days —
    -- the impediment was recorded but nothing fell to forfeiture — so the days side
    -- is not made bidirectional). The IS NOT NULL guard keeps the comparison
    -- NULL-safe.
    CONSTRAINT vacation_settlements_feriehindring_paired CHECK (
        (feriehindring_reason IS NOT NULL)
        = (review_disposition IS NOT NULL AND review_disposition = 'FERIEHINDRING')
        AND (
            feriehindring_transfer_days = 0
            OR (review_disposition IS NOT NULL AND review_disposition = 'FERIEHINDRING')
        )
    )
);

-- Partial-unique-index: at most one ACTIVE (non-REVERSED) settlement per
-- (employee, type, year). ADR-018 D8 single-active live-row pattern; REVERSED
-- rows are excluded so a reversal can be superseded by a fresh sequence.
CREATE UNIQUE INDEX IF NOT EXISTS idx_vacation_settlements_active
    ON vacation_settlements (employee_id, entitlement_type, entitlement_year)
    WHERE settlement_state <> 'REVERSED';

CREATE INDEX IF NOT EXISTS idx_vacation_settlements_employee
    ON vacation_settlements (employee_id);

-- vacation_transfer_agreements — the §21 stk.2 written transfer-agreement
-- record (ADR-033 D8). One agreement per (employee, year, type). The §21 stk.2
-- 31-Dec deadline is enforced in the ENDPOINT via a business-clock comparison,
-- NOT a DB CHECK (agreement_date is recorded as-stated). recorded_by is the HR
-- actor (TEXT = users.user_id, not a declared FK — parallels the actor_id audit columns).
CREATE TABLE IF NOT EXISTS vacation_transfer_agreements (
    employee_id         TEXT          NOT NULL REFERENCES users(user_id),
    entitlement_year    INT           NOT NULL,
    entitlement_type    TEXT          NOT NULL,
    transfer_days       NUMERIC(6,2)  NOT NULL CHECK (transfer_days >= 0),
    agreement_date      DATE          NOT NULL,
    recorded_by         TEXT          NOT NULL,
    version             BIGINT        NOT NULL DEFAULT 1,
    created_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    PRIMARY KEY (employee_id, entitlement_year, entitlement_type)
);

CREATE INDEX IF NOT EXISTS idx_vacation_transfer_agreements_employee
    ON vacation_transfer_agreements (employee_id);

-- vacation_settlement_audit — append-only audit for vacation_settlements.
-- Mirrors entitlement_config_audit (L1382) / user_agreement_codes_audit (L573):
-- BIGSERIAL audit_id PK, action CHECK enum (all 4 values up-front for forward-
-- compat — S68 emits CREATED/UPDATED; REVERSED maps to UPDATED, DELETED reserved),
-- previous_data/new_data JSONB, version_before/version_after (ADR-019 D8 version-
-- transition columns), actor_id/actor_role, audit_at (S34-era column name). No FK
-- on the settlement key because reversal histories are FK-stable but the audit
-- stream must survive any future row deletion (precedent: audit tables carry no FK).
CREATE TABLE IF NOT EXISTS vacation_settlement_audit (
    audit_id            BIGSERIAL     PRIMARY KEY,
    employee_id         TEXT          NOT NULL,
    entitlement_type    TEXT          NOT NULL,
    entitlement_year    INT           NOT NULL,
    sequence            INT           NOT NULL,
    action              TEXT          NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED')),
    previous_data       JSONB         NULL,
    new_data            JSONB         NULL,
    version_before      BIGINT        NULL,
    version_after       BIGINT        NULL,
    actor_id            TEXT          NOT NULL,
    actor_role          TEXT          NOT NULL,
    audit_at            TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_vacation_settlement_audit_employee
    ON vacation_settlement_audit (employee_id);
CREATE INDEX IF NOT EXISTS idx_vacation_settlement_audit_at
    ON vacation_settlement_audit (audit_at);

-- vacation_debt_decisions — what HR decided about vacation days a person owes
-- from a finished vacation year (TASK-15706). One row per person and year.
-- earned / brought_in / taken are the numbers the decision was made on; NUMERIC
-- without a scale, so they are stored exactly as read and "the same numbers"
-- can be told. No key on a settlement row: a debt can exist without one.
CREATE TABLE IF NOT EXISTS vacation_debt_decisions (
    employee_id         TEXT          NOT NULL REFERENCES users(user_id),
    entitlement_year    INT           NOT NULL,
    cause               TEXT          NOT NULL CHECK (cause IN ('AGREED_ADVANCE', 'ERROR_OR_CORRECTION')),
    outcome             TEXT          NOT NULL CHECK (outcome IN ('CLAIMED', 'GIVEN_UP', 'WITHDRAWN')),
    reason              TEXT          NOT NULL CHECK (btrim(reason) <> ''),
    earned              NUMERIC       NOT NULL,
    brought_in          NUMERIC       NOT NULL,
    taken               NUMERIC       NOT NULL,
    version             BIGINT        NOT NULL DEFAULT 1,
    decided_by          TEXT          NOT NULL,
    decided_at          TIMESTAMPTZ   NOT NULL,   -- the application's clock, no DB default
    PRIMARY KEY (employee_id, entitlement_year)
);

-- vacation_debt_decision_audit — append-only, every version of a decision with
-- the whole row, the reason included. Same convention as vacation_settlement_audit.
CREATE TABLE IF NOT EXISTS vacation_debt_decision_audit (
    audit_id            BIGSERIAL     PRIMARY KEY,
    employee_id         TEXT          NOT NULL,
    entitlement_year    INT           NOT NULL,
    action              TEXT          NOT NULL CHECK (action IN ('CREATED', 'UPDATED')),
    previous_data       JSONB         NULL,
    new_data            JSONB         NOT NULL,
    version_before      BIGINT        NULL,
    version_after       BIGINT        NOT NULL,
    actor_id            TEXT          NOT NULL,
    actor_role          TEXT          NOT NULL,
    audit_at            TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_vacation_debt_decision_audit_employee
    ON vacation_debt_decision_audit (employee_id);
CREATE INDEX IF NOT EXISTS idx_vacation_debt_decision_audit_at
    ON vacation_debt_decision_audit (audit_at);

-- vacation_transfer_agreement_audit — append-only audit for
-- vacation_transfer_agreements. Same convention as vacation_settlement_audit.
CREATE TABLE IF NOT EXISTS vacation_transfer_agreement_audit (
    audit_id            BIGSERIAL     PRIMARY KEY,
    employee_id         TEXT          NOT NULL,
    entitlement_year    INT           NOT NULL,
    entitlement_type    TEXT          NOT NULL,
    action              TEXT          NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED')),
    previous_data       JSONB         NULL,
    new_data            JSONB         NULL,
    version_before      BIGINT        NULL,
    version_after       BIGINT        NULL,
    actor_id            TEXT          NOT NULL,
    actor_role          TEXT          NOT NULL,
    audit_at            TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_vacation_transfer_agreement_audit_employee
    ON vacation_transfer_agreement_audit (employee_id);
CREATE INDEX IF NOT EXISTS idx_vacation_transfer_agreement_audit_at
    ON vacation_transfer_agreement_audit (audit_at);

-- schema_migrations ledger entry — documentary for S68 greenfield-only, forward-
-- compat marker if init.sql ever runs against an older database.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s68-adr033-vacation-settlement', 'ADR-033 D5/D8: vacation_settlements (composite PK (employee_id, entitlement_type, entitlement_year, sequence) + partial-unique-active index WHERE settlement_state <> REVERSED — ADR-018 D8 single-active live-row pattern; settlement_state/trigger/review_disposition CHECK enums; per-bucket transfer/payout/forfeit_days; paired-nullable payout_reconciled_at/by CHECK; ADR-019 If-Match version) + vacation_transfer_agreements (§21 written record, PK (employee_id, entitlement_year, entitlement_type); 31-Dec deadline enforced in endpoint not DB) + two append-only audit tables (ADR-019 D8 version-transition columns, mirror entitlement_config_audit/user_agreement_codes_audit). Greenfield only — no production data.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- SPRINT 69 / ADR-033 — Vacation Settlement §24 Payroll staging (slice 1b)
--   Greenfield schema for the durable §24 year-end auto-payout staging
--   pipeline. The S69 Payroll emitter CONSUMES the slice-1a VacationAutoPaidOut
--   event and, in ONE transaction, writes (1) a consumer inbox/checkpoint row —
--   the authoritative exactly-once dedup keyed by the source event_id (ADR-033
--   D4 consumer-checkpoint) — and (2) one immutable, money-free staged export
--   line (ADR-033 D5 sequence/bucket; D7 the line carries the wage-type natural-
--   key components ok_version/agreement_code/position). The line is MONEY-FREE:
--   hours holds the §24 day-count (PayoutDays) and amount is pinned to 0 at the
--   schema level (ADR-033 D1 — SLS owns ALL kroner incl. the rate). These tables
--   are brand-new in S69 so CREATE TABLE IF NOT EXISTS is legacy-safe (the table
--   does not exist on a pre-existing DB → it is created on re-apply); no S25-style
--   follow-up ALTER guard is needed (that case applies only to columns/CHECKs on
--   an EXISTING table). FK employee_id → users(user_id) (TEXT) matches every
--   existing employee-keyed table. source_event_id references events.event_id
--   (L23 event_id UUID NOT NULL UNIQUE) CONCEPTUALLY — the consumed
--   VacationAutoPaidOut — but carries no declared FK (the event store is a
--   separate bounded context / cross-process boundary; parallels the audit
--   actor_id columns). Delivery is staged-only this sprint: NO mutable
--   delivery_status column (Step-0b W2 — outbound delivery state is a future
--   slice's separate concern; the row's existence == "staged").
-- =========================================================================

-- settlement_payroll_inbox — consumer inbox/checkpoint (ADR-033 D4). The
-- AUTHORITATIVE exactly-once dedup: PK = (source_event_id, bucket) — S71 slice 3b
-- (SPRINT-71 R7) widened the S69 single-column source_event_id PK so ONE consumed
-- event may legally checkpoint MULTIPLE buckets (the SettlementReversed consumer
-- compensates every staged bucket of the reversed settlement row, one checkpoint
-- per (event, bucket), all written atomically in ONE tx — no partial subset can
-- commit). A redelivered event collides per bucket and the consumer is a no-op.
-- processing_status drives a retry lifecycle: RETRY_PENDING is the ONLY
-- non-terminal status; the lifecycle is RETRY_PENDING -> {PROCESSED |
-- SKIPPED_RECONCILED | SKIPPED_VOIDED | DEAD_LETTER} and writes move MONOTONICALLY
-- toward a terminal status (a terminal row is never reopened — ADR-033 D4 /
-- Sprint-69 Step-0b C2-B1/C3-B1/C4-B1; SPRINT-71 R7 extends the monotonic rule
-- per bucket AND at event level). SKIPPED_RECONCILED is the reconcile XOR claim
-- outcome (the operator marked payout_reconciled_at before the emitter claimed
-- the bucket → no line is staged). SKIPPED_VOIDED (S71/R6/R9) records the
-- under-lock active-settlement re-check outcome: the settlement row was REVERSED
-- (or the §26 request VOIDED) before this consumer staged → no line, terminal.
-- DEAD_LETTER parks an exhausted-retry/poison/collision row for operator
-- inspection (last_error carries the cause). A payout that lacks a pay code is
-- RETRY_PENDING with missing_pay_code filled: it waits and uses none of its
-- tries, so it is not given up for lacking a code; other faults still count
-- (QUAL-066, QUAL-351).
--
-- The '_EVENT' sentinel bucket (SPRINT-71 R7): EVENT-level rows that are not
-- bucket-scoped key at bucket = '_EVENT'. A TERMINAL '_EVENT' row (DEAD_LETTER —
-- poison/collision/retry-budget) is mutually exclusive with real-bucket
-- checkpoints and suppresses ALL subsequent processing of that source event
-- (bucket-keyed status reads MUST treat it as covering every bucket); transient
-- failure diagnostics (RETRY_PENDING attempts/last_error) ALSO key at '_EVENT'
-- (non-terminal) and are PROMOTED to the terminal status when the event later
-- completes (the event-level monotonic completion). A SettlementReversed event
-- with nothing to compensate writes a terminal '_EVENT' PROCESSED no-op
-- checkpoint.
--
-- The settlement-identity columns (employee_id, entitlement_type, entitlement_year,
-- sequence) are NULLABLE — ONLY to permit a poison/parse-failure DEAD_LETTER
-- row. When EventSerializer.Deserialize of a settlement event payload throws, the
-- event has NO recoverable identity, so the emitter dead-letters it at
-- (source_event_id, '_EVENT') (status DEAD_LETTER + last_error; identity columns
-- NULL) to mark it terminal and stop the poll from re-selecting it forever (S69
-- Step-7a FIX 1; bucket is NOT NULL since S71 — the poison row carries the
-- '_EVENT' sentinel instead of NULL). EVERY normal (claim/skip/retry) inbox write
-- still populates all four identity columns; the nullable employee_id FK is
-- enforced on non-null values only. The `sequence` column carries the line's
-- EXPORT sequence (SPRINT-71 R1/R2: original lines = the odd settlement-row
-- sequence 2g−1; compensating reversal lines = the even export sequence 2g).
CREATE TABLE IF NOT EXISTS settlement_payroll_inbox (
    source_event_id     UUID          NOT NULL,      -- events.event_id of the consumed settlement event; (source_event_id, bucket) is the authoritative consumer dedup
    employee_id         TEXT          NULL REFERENCES users(user_id),   -- NULL only on a poison/parse-failure DEAD_LETTER row (no recoverable identity)
    entitlement_type    TEXT          NULL,          -- NULL only on a poison DEAD_LETTER row
    entitlement_year    INT           NULL,          -- NULL only on a poison DEAD_LETTER row
    sequence            INT           NULL,          -- the EXPORT sequence (R1/R2); NULL only on a poison DEAD_LETTER row
    bucket              TEXT          NOT NULL,      -- 'AUTO_PAYOUT_24' / 'TERMINATION_PAYOUT_26' for bucket checkpoints; '_EVENT' for event-level rows (poison, diagnostics, no-op)
    processing_status   TEXT          NOT NULL,
    attempts            INT           NOT NULL DEFAULT 0 CHECK (attempts >= 0),
    last_error          TEXT          NULL,
    next_attempt_at     TIMESTAMPTZ   NULL,          -- not tried again before this; NULL = due
    missing_pay_code    TEXT          NULL,          -- 'pay type, agreement, OK version[, position]' the payout waits for; NULL = not waiting
    processed_at        TIMESTAMPTZ   NULL,
    created_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    CONSTRAINT settlement_payroll_inbox_pkey PRIMARY KEY (source_event_id, bucket),
    CONSTRAINT settlement_payroll_inbox_processing_status CHECK (
        processing_status IN ('RETRY_PENDING', 'PROCESSED', 'SKIPPED_RECONCILED', 'SKIPPED_VOIDED', 'DEAD_LETTER')
    )
);

-- Retry-selection driver: the poll scans only RETRY_PENDING rows (the single
-- non-terminal status), so a partial index keeps the working set hot and small.
CREATE INDEX IF NOT EXISTS idx_settlement_payroll_inbox_retry_pending
    ON settlement_payroll_inbox (processing_status)
    WHERE processing_status = 'RETRY_PENDING';

-- Settlement-bucket lookup (correlate an inbox row back to its settlement key).
CREATE INDEX IF NOT EXISTS idx_settlement_payroll_inbox_settlement
    ON settlement_payroll_inbox (employee_id, entitlement_type, entitlement_year, sequence, bucket);

-- HR's list of what payroll has not received reads the open event rows on every load,
-- so finished rows must cost it nothing. HrFollowUpPayrollReadRepository repeats this
-- condition word for word: PostgreSQL uses the index only when the query implies it.
CREATE INDEX IF NOT EXISTS idx_settlement_payroll_inbox_open
    ON settlement_payroll_inbox (created_at)
    WHERE bucket = '_EVENT' AND processing_status IN ('DEAD_LETTER', 'RETRY_PENDING');

-- settlement_export_lines — the durable, IMMUTABLE, money-free staged §24 payout
-- line (ADR-033 D5/D7; B5). One line per settlement bucket: the UNIQUE business
-- key (employee_id, entitlement_type, entitlement_year, sequence, bucket) is the
-- authoritative LINE dedup (the inbox PK dedups the consumed EVENT; this UNIQUE
-- dedups the staged LINE — both guards are load-bearing). wage_type is the
-- resolved sentinel lønart (SLS_TBD_S24 this sprint — dated ADR-020 config data,
-- swappable later). hours holds the §24 day-count (PayoutDays); amount is pinned
-- to 0 by CHECK — the MONEY-FREE invariant (ADR-033 D1; SLS owns the rate). The
-- line carries the full wage-type natural-key components ok_version/agreement_code/
-- position (ADR-033 D7) captured in the slice-1a snapshot so replay is
-- deterministic (no live mapping lookup). source_event_id is the originating
-- VacationAutoPaidOut event_id (collision verification, C2-B2). The row is
-- IMMUTABLE and staged-only this sprint — its existence == "staged"; there is
-- deliberately NO mutable delivery_status column (Step-0b W2).
CREATE TABLE IF NOT EXISTS settlement_export_lines (
    line_id             BIGSERIAL     PRIMARY KEY,
    employee_id         TEXT          NOT NULL REFERENCES users(user_id),
    entitlement_type    TEXT          NOT NULL,
    entitlement_year    INT           NOT NULL,
    sequence            INT           NOT NULL,
    bucket              TEXT          NOT NULL,       -- 'AUTO_PAYOUT_24'
    wage_type           TEXT          NOT NULL,       -- the resolved sentinel lønart (SLS_TBD_S24 this sprint)
    hours               NUMERIC(8,2)  NOT NULL CHECK (hours >= 0),                    -- the §24 day-count (PayoutDays); the line is money-free
    amount              NUMERIC(12,2) NOT NULL DEFAULT 0 CHECK (amount = 0),          -- money-free pinned at schema level (ADR-033 D1; SLS owns kroner)
    ok_version          TEXT          NOT NULL,
    agreement_code      TEXT          NOT NULL,
    position            TEXT          NOT NULL DEFAULT '',
    period_start        DATE          NOT NULL,
    period_end          DATE          NOT NULL,
    source_event_id     UUID          NOT NULL,       -- the originating settlement event_id (collision verification, C2-B2)
    -- S71 slice 3b (SPRINT-71 R8): reversal-line discrimination. A REVERSAL line is the
    -- compensating entry for exactly one earlier line — it copies the compensated line's
    -- mapping/period/quantity, points at it via reverses_line_id (the source event id
    -- identifies the reversal EVENT, not the original LINE — the FK is the unambiguous
    -- reference) and uses the R1 even export sequence. hours stays >= 0: direction is
    -- line_kind + SLS-side semantics, NEVER a negative quantity. Pre-S71 rows backfill
    -- line_kind='ORIGINAL' via the DEFAULT (legacy path: the
    -- 's71-slice3b-termination-emission-schema' block near EOF). Originals are never
    -- mutated or deleted (R9/P3) — reversal is purely additive.
    line_kind           TEXT          NOT NULL DEFAULT 'ORIGINAL',
    reverses_line_id    BIGINT        NULL,
    created_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    created_by          TEXT          NOT NULL,       -- the emitter identity
    CONSTRAINT settlement_export_lines_line_kind CHECK (
        line_kind IN ('ORIGINAL', 'REVERSAL')
    ),
    -- A line carries a reverses pointer IFF it is a REVERSAL line (line_kind is NOT NULL,
    -- so the equality is never NULL-ambiguous on the right side).
    CONSTRAINT settlement_export_lines_reversal_pairing CHECK (
        (reverses_line_id IS NOT NULL) = (line_kind = 'REVERSAL')
    ),
    CONSTRAINT settlement_export_lines_reverses_line_fk
        FOREIGN KEY (reverses_line_id) REFERENCES settlement_export_lines (line_id)
);

-- Authoritative LINE dedup: at most one §24 line per settlement bucket.
CREATE UNIQUE INDEX IF NOT EXISTS idx_settlement_export_lines_bucket
    ON settlement_export_lines (employee_id, entitlement_type, entitlement_year, sequence, bucket);

CREATE INDEX IF NOT EXISTS idx_settlement_export_lines_employee
    ON settlement_export_lines (employee_id);

-- schema_migrations ledger entry — documentary for S69 greenfield-only, forward-
-- compat marker if init.sql ever runs against an older database.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s69-adr033-slice1b-payroll-staging', 'ADR-033 D4/D5/D7: settlement_payroll_inbox (consumer inbox/checkpoint, PK source_event_id = events.event_id of the consumed VacationAutoPaidOut — authoritative exactly-once dedup; processing_status CHECK {RETRY_PENDING, PROCESSED, SKIPPED_RECONCILED, DEAD_LETTER} with RETRY_PENDING the sole non-terminal status and writes monotonic toward terminal; the settlement-identity columns employee_id/entitlement_type/entitlement_year/sequence/bucket are NULLABLE ONLY to permit a poison/parse-failure DEAD_LETTER row keyed solely by source_event_id, S69 Step-7a FIX 1 — normal rows populate all five; attempts>=0; partial index on processing_status WHERE RETRY_PENDING) + settlement_export_lines (immutable money-free staged §24 payout line; UNIQUE business key (employee_id, entitlement_type, entitlement_year, sequence, bucket) = authoritative line dedup; hours holds the day-count (PayoutDays); amount pinned to 0 by CHECK = money-free invariant (ADR-033 D1, SLS owns the rate); carries wage_type + the wage-type natural-key components ok_version/agreement_code/position (D7); NO mutable delivery_status column — staged-only, Step-0b W2). Greenfield only — no production data.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- =========================================================================
-- S69 / TASK-6903 — §24 vacation-settlement auto-payout wage-type mapping
--   (ADR-033 slice 1b). The settlement_export_lines.wage_type for an §24
--   AUTO_PAYOUT_24 bucket resolves through wage_type_mappings on the new
--   time_type VACATION_SETTLEMENT_PAYOUT. This sprint the resolved lønart is a
--   PLACEHOLDER sentinel (SLS_TBD_S24) — the real SLS code AND the line format
--   are UNVERIFIED, deferred to a future SLS-dialogue task. The outbound
--   delivery guard (sibling task) fail-closed REFUSES to deliver any line whose
--   wage_type is the sentinel, so a wrong real payout cannot escape (one of the
--   triple-locks; the others are the D13 go-live gate + delivery disabled this
--   sprint). Swapping the real code in later is a one-row ADR-020 effective-dated
--   change (a new open row supersedes this one) — NOT a rebuild (owner insight).
--
-- ADR-020 versioned natural key (time_type, ok_version, agreement_code, position):
--   position = '' (national; ADR-033 D12 — §24 settlement is GLOBAL, does not
--   vary by institution; the natural key still records the position axis).
--   effective_from = '2020-01-01' + effective_to NULL (open row) mirrors every
--   existing wage_type_mappings seed (the partial-unique-open-row form).
--
-- Coverage MUST mirror the existing VACATION → SLS_0510 (agreement_code,
--   ok_version) set EXACTLY so §24 auto-payout resolves for every agreement/OK a
--   vacation employee can be under — that set is 10 pairs: {AC, HK, PROSA,
--   AC_RESEARCH, AC_TEACHING} × {OK24, OK26} (AC_RESEARCH/AC_TEACHING are the
--   AC sub-position agreement_codes seeded for academic variants, L1031-1097).
--
-- schema_migrations-guarded + idempotent (NOT a bare INSERT — a bare INSERT
--   would dupe/error on a legacy DB re-apply; Step-0b W3). The guard short-
--   circuits on re-apply; the inner ON CONFLICT DO NOTHING is the belt-and-
--   suspenders the other seeds use. Greenfield + legacy converge identically.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s69-s24-settlement-wage-type', 'ADR-033 slice 1b — §24 VACATION_SETTLEMENT_PAYOUT -> placeholder SLS_TBD_S24, ADR-020 versioned (effective-dated open row), position '''' national (D12 settlement GLOBAL), covering the full existing-VACATION agreement/OK matrix {AC,HK,PROSA,AC_RESEARCH,AC_TEACHING}x{OK24,OK26}; sentinel refused by the outbound delivery guard; real SLS code+line format deferred to SLS dialogue (D1 money-free, the line carries a day-count).')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, description, effective_from) VALUES
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK24', 'AC',          '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK24', 'HK',          '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK24', 'PROSA',       '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK24', 'AC_RESEARCH', '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK24', 'AC_TEACHING', '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK26', 'AC',          '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK26', 'HK',          '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK26', 'PROSA',       '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK26', 'AC_RESEARCH', '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_SETTLEMENT_PAYOUT', 'SLS_TBD_S24', 'OK26', 'AC_TEACHING', '', 'PLACEHOLDER - §24 vacation auto-payout (Ferielov §24); real SLS code TBD via SLS dialogue', '2020-01-01')
    ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;
END
$$;

-- =========================================================================
-- S70 / ADR-033 slice 3a — users.employment_end_date + users.end_date_deactivated
--   (the leaver model; SPRINT-70 TASK-7000, pinned rules R1 + R11).
--
-- employment_end_date (DATE NULL) — HR-managed end-of-employment date.
--   NULL = employed / no end date set. Semantics: the LAST day employed — the
--   deactivation lifecycle flips is_active=false when the Copenhagen business
--   date > employment_end_date (R1/R2; enforced in the Backend lifecycle +
--   SettlementCloseService Step A, never in the schema). Like
--   employment_start_date (S60/ADR-030) it is an explicit, NON-dated pure
--   input (never read ambiently); an HR correction fixes a wrong fact (NOT a
--   versioned/bitemporal policy change). RBAC: never exposed in JWT /
--   Employee payloads / export. GDPR (Article 17): erasure deferred WITH
--   ADR-025 D3 (the S59 birth_date / S60 employment_start_date precedent
--   annotation; D3 Part B not yet built — field joins the D3 erasure column
--   set, recorded at sprint close).
--
-- end_date_deactivated (BOOLEAN NOT NULL DEFAULT FALSE) — deactivation
--   PROVENANCE flag (SPRINT-70 R1). This column exists because is_active has
--   TWO writers: the end-date lifecycle AND the pre-existing admin soft-delete
--   (AdminEndpoints user PUT). Set TRUE only by the end-date lifecycle when IT
--   flips is_active=false (same-tx past-dated set, or the Step-A poller flip);
--   the admin soft-delete second writer NEVER touches it. Clearing the end
--   date reactivates ONLY when this flag is TRUE (then resets it to FALSE) —
--   clearing an end date on a manually-deactivated user clears the date but
--   does NOT reactivate (R1c/R1d).
--
-- Audit: users_audit (L617-628) stores full-row JSONB snapshots in
-- previous_data/new_data — it uses NO explicit per-column list, so both new
-- columns are captured automatically with no audit-table change required
-- (same as the S59 birth_date / S60 employment_start_date precedent).
--
-- The base `CREATE TABLE IF NOT EXISTS users` (L456) bakes both columns for
-- greenfield databases but is a no-op on a legacy DB (the S68 lesson) — this
-- schema_migrations-guarded ALTER block (s68-vacation-reset-month-check guard
-- pattern) is what upgrades pre-existing databases. ADD COLUMN IF NOT EXISTS
-- keeps the ALTERs themselves idempotent (belt-and-suspenders on top of the
-- ledger guard). No CHECK constraints, no indexes (none pinned by the plan).
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s70-employment-end-date', 'ADR-033 slice 3a (SPRINT-70 R1/R11): users.employment_end_date DATE NULL (HR-managed; LAST day employed; lifecycle deactivates when Copenhagen business date > end date; non-dated pure input; never in JWT/Employee payloads/export; erasure deferred WITH ADR-025 D3) + users.end_date_deactivated BOOLEAN NOT NULL DEFAULT FALSE (deactivation provenance — is_active has two writers; set only by the end-date lifecycle; clear-end-date reactivates only when TRUE). users_audit full-row JSONB captures both, no audit change.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    ALTER TABLE users ADD COLUMN IF NOT EXISTS employment_end_date DATE NULL;

    ALTER TABLE users ADD COLUMN IF NOT EXISTS end_date_deactivated BOOLEAN NOT NULL DEFAULT FALSE;
END
$$;

-- =========================================================================
-- SPRINT 71 / ADR-033 slice 3b — TERMINATION payroll emission + reversal
--   infrastructure schema (SPRINT-71 TASK-7100; pinned rules R3/R5/R6/R8).
--
-- Four schema units:
--   (1) termination_payout_requests — the §26 anmodning record (R6). Ferieloven
--       §26 stk.1 pays "efter anmodning": the REQUEST, not the settlement,
--       drives the staged SLS_TBD_S26 line. Keyed to the EXACT settlement row
--       via a composite FK onto vacation_settlements' PK (employee_id,
--       entitlement_type, entitlement_year, sequence) — never the bare year
--       tuple (R2: requests/CAS key on the SETTLEMENT sequence; consumers
--       derive the EXPORT sequence per R1). Lifecycle OPEN -> LINE_STAGED ->
--       VOIDED_BY_REVERSAL (D-D: no external-payment variant in 3b; D-E:
--       reversal VOIDs the open request in the same tx and HR re-records
--       against the new settlement row). The partial-unique index pins ONE
--       non-voided request per settlement row. Brand-new table, so the
--       top-level CREATE TABLE IF NOT EXISTS is legacy-safe by construction
--       (the S69 settlement_payroll_inbox precedent) — only the EXISTING-table
--       changes ride the guarded DO block below.
--   (2) vacation_settlements.bare_reversal_not_due (R3) — durable not-due
--       marker for a bare reversal (reverse WITHOUT a superseding settlement).
--       CHECK: TRUE only on REVERSED rows. The Step-B enumeration anti-join
--       treats a marker-holding tuple as not-due, so a bare-reversed tuple is
--       never re-enumerated; nothing in 3b clears the marker (terminal — the
--       REHIRE/recovery follow-up owns marker-clearing + the R1 g+1 revival).
--   (3) vacation_settlements review-disposition widening (R5) — MODREGNING
--       (§7 stk.1 deduct-in-full) and WAIVED (waive-in-full) join FORFEIT/DEFER;
--       the disposition/state coupling now lets a DEFER-marked row be REVERSED
--       with its DEFER history preserved; claim_disposition_days records the
--       §7/waiver resolved quantity in its own column (never in forfeit_days —
--       a §7/waived claim must never read as §34 forfeiture).
--   (4) settlement_export_lines reversal shape (R8) — immutable
--       line_kind ORIGINAL/REVERSAL (existing rows legacy-backfill to ORIGINAL
--       via the DEFAULT) + reverses_line_id self-FK, paired by CHECK
--       (reverses_line_id IS NOT NULL ⟺ line_kind = 'REVERSAL').
--
-- All four are baked into the base CREATEs above for greenfield databases; the
-- schema_migrations-guarded DO block below is what upgrades a pre-S71 database
-- (the S68 reset-month-check / S70 employment-end-date pattern, 3-path
-- idempotent: fresh inline DDL authoritative; guarded ALTERs cover legacy;
-- re-run is a ledger-guarded no-op). CHECK changes use DROP-IF-EXISTS +
-- re-ADD with PINNED constraint names so greenfield and legacy converge on
-- identical names; every widened CHECK is a strict superset of its
-- predecessor, so the re-ADD validates legacy rows without remediation.
--
-- The S71-SLICE3B-SEGMENT markers below are extracted VERBATIM by
-- Slice3bLegacyMigrationTests (the migration-idempotence harness runs this
-- exact segment against a reconstructed pre-S71 schema, twice) — keep the
-- marker lines intact and keep all S71 DDL between them.
-- =========================================================================
-- S71-SLICE3B-SEGMENT-BEGIN

-- termination_payout_requests — the §26 payout-request record (R6/R2).
-- request_id is a surrogate PK (BIGSERIAL, the settlement_export_lines.line_id
-- convention) because VOIDED history rows coexist with a later non-voided
-- request for the same settlement row — uniqueness of the LIVE request is the
-- partial-unique index below, not the PK. employee_id additionally FKs
-- users(user_id) directly (every employee-keyed table's convention) on top of
-- the composite settlement FK. request_date is the as-stated HR-recorded
-- anmodning date (DATE, the vacation_transfer_agreements.agreement_date
-- evidence convention — created_at records insertion time); recorded_by is the
-- HR actor (TEXT = users.user_id, not a declared FK — parallels the audit
-- actor_id columns); evidence_note is free-text request evidence. version is
-- the ADR-019 If-Match/CAS row-version. state has NO default — every writer
-- states the lifecycle state explicitly.
CREATE TABLE IF NOT EXISTS termination_payout_requests (
    request_id              BIGSERIAL     PRIMARY KEY,
    employee_id             TEXT          NOT NULL REFERENCES users(user_id),
    entitlement_type        TEXT          NOT NULL,
    entitlement_year        INT           NOT NULL,
    settlement_sequence     INT           NOT NULL,
    state                   TEXT          NOT NULL,
    request_date            DATE          NOT NULL,
    recorded_by             TEXT          NOT NULL,
    evidence_note           TEXT          NULL,
    version                 BIGINT        NOT NULL DEFAULT 1,
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    updated_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    CONSTRAINT termination_payout_requests_state CHECK (
        state IN ('OPEN', 'LINE_STAGED', 'VOIDED_BY_REVERSAL')
    ),
    CONSTRAINT termination_payout_requests_positive_version CHECK (version >= 1),
    CONSTRAINT termination_payout_requests_settlement_fk
        FOREIGN KEY (employee_id, entitlement_type, entitlement_year, settlement_sequence)
        REFERENCES vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence)
);

-- ONE non-voided request per settlement row (R6). VOIDED_BY_REVERSAL rows are
-- excluded so HR can re-record after a reversal (D-E) while the voided history
-- stays on the table.
CREATE UNIQUE INDEX IF NOT EXISTS idx_termination_payout_requests_nonvoided
    ON termination_payout_requests (employee_id, entitlement_type, entitlement_year, settlement_sequence)
    WHERE state <> 'VOIDED_BY_REVERSAL';

CREATE INDEX IF NOT EXISTS idx_termination_payout_requests_employee
    ON termination_payout_requests (employee_id);

-- schema_migrations-guarded legacy upgrade block (the s68-vacation-reset-month-check
-- / s70-employment-end-date guard pattern). Ordering discipline (SPRINT-71 W1):
-- additive defaulted/nullable COLUMNS land first (existing rows stay valid), CHECKs
-- land after their columns, and every widened CHECK admits every row its predecessor
-- admitted — no intermediate state violates a constraint and no remediation UPDATE
-- is needed. On a greenfield DB this block still runs once (first apply inserts the
-- ledger row): the ADD COLUMN IF NOT EXISTS calls no-op and the DROP/re-ADD
-- constraint pairs recreate the identical baked-in constraints — convergent.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s71-slice3b-termination-emission-schema', 'ADR-033 slice 3b (SPRINT-71 TASK-7100, R3/R5/R6/R8): termination_payout_requests (§26 anmodning record; composite FK onto vacation_settlements PK; state OPEN/LINE_STAGED/VOIDED_BY_REVERSAL; partial-unique ONE non-voided request per settlement row; ADR-019 version) + vacation_settlements.bare_reversal_not_due BOOLEAN NOT NULL DEFAULT FALSE (R3 durable bare-reversal not-due marker, CHECK TRUE only on REVERSED rows) + review_disposition CHECK widened with MODREGNING/WAIVED + disposition-state CHECK widened so a DEFER-marked row can be REVERSED with DEFER history preserved + claim_disposition_days NUMERIC(6,2) NULL (the §7/waiver resolved day-count — never left in forfeit_days; CHECK non-negative + non-null IFF review_disposition MODREGNING/WAIVED) + settlement_export_lines.line_kind ORIGINAL/REVERSAL (existing rows backfill ORIGINAL via DEFAULT) + reverses_line_id BIGINT NULL self-FK to line_id with pairing CHECK (non-null IFF REVERSAL). The request table itself is created by the top-level CREATE TABLE IF NOT EXISTS (brand-new, legacy-safe by construction); this block carries the EXISTING-table ALTERs for pre-S71 databases.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- ── vacation_settlements (R3 + R5) ─────────────────────────────────────
    -- Columns first. Both are additive (nullable / defaulted): legacy rows
    -- backfill claim_disposition_days=NULL + bare_reversal_not_due=FALSE,
    -- which every CHECK added below admits.
    ALTER TABLE vacation_settlements
    ADD COLUMN IF NOT EXISTS claim_disposition_days NUMERIC(6,2) NULL;

    ALTER TABLE vacation_settlements
    ADD COLUMN IF NOT EXISTS bare_reversal_not_due BOOLEAN NOT NULL DEFAULT FALSE;

    -- The S68 base CREATE carried review_disposition's value set as an INLINE
    -- column CHECK, which PostgreSQL auto-named vacation_settlements_review_disposition_check
    -- on a legacy DB; the S71 greenfield CREATE bakes the widened NAMED form.
    -- DROP both forms, re-ADD the named widened form — both paths converge on
    -- the pinned name. Widened set is a superset (FORFEIT/DEFER still valid).
    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_review_disposition_check;

    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_review_disposition;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_review_disposition
    CHECK (
        review_disposition IS NULL
        OR review_disposition IN ('FORFEIT', 'DEFER', 'MODREGNING', 'WAIVED')
    );

    -- Widened coupling: DEFER now admits REVERSED (history preserved on
    -- reversal); MODREGNING/WAIVED behave like FORFEIT (resolved — never
    -- PENDING_REVIEW). Superset of the S68 form: DEFER∧PENDING_REVIEW and
    -- FORFEIT∧¬PENDING_REVIEW both still pass, so legacy rows validate.
    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_disposition_state;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_disposition_state
    CHECK (
        review_disposition IS NULL
        OR (review_disposition = 'DEFER' AND settlement_state IN ('PENDING_REVIEW', 'REVERSED'))
        OR (review_disposition IN ('FORFEIT', 'MODREGNING', 'WAIVED') AND settlement_state <> 'PENDING_REVIEW')
    );

    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_bare_reversal_reversed_only;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_bare_reversal_reversed_only
    CHECK (bare_reversal_not_due = FALSE OR settlement_state = 'REVERSED');

    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_claim_disposition_nonneg;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_claim_disposition_nonneg
    CHECK (claim_disposition_days IS NULL OR claim_disposition_days >= 0);

    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_claim_disposition_paired;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_claim_disposition_paired
    CHECK (
        (claim_disposition_days IS NOT NULL)
        = (review_disposition IS NOT NULL AND review_disposition IN ('MODREGNING', 'WAIVED'))
    );

    -- ── settlement_export_lines (R8) ───────────────────────────────────────
    -- line_kind's DEFAULT 'ORIGINAL' is the legacy backfill: every pre-S71 row
    -- (all of them §24 originals) becomes ORIGINAL with reverses_line_id NULL,
    -- which the pairing CHECK admits.
    ALTER TABLE settlement_export_lines
    ADD COLUMN IF NOT EXISTS line_kind TEXT NOT NULL DEFAULT 'ORIGINAL';

    ALTER TABLE settlement_export_lines
    ADD COLUMN IF NOT EXISTS reverses_line_id BIGINT NULL;

    ALTER TABLE settlement_export_lines
    DROP CONSTRAINT IF EXISTS settlement_export_lines_line_kind;

    ALTER TABLE settlement_export_lines
    ADD CONSTRAINT settlement_export_lines_line_kind
    CHECK (line_kind IN ('ORIGINAL', 'REVERSAL'));

    ALTER TABLE settlement_export_lines
    DROP CONSTRAINT IF EXISTS settlement_export_lines_reverses_line_fk;

    ALTER TABLE settlement_export_lines
    ADD CONSTRAINT settlement_export_lines_reverses_line_fk
    FOREIGN KEY (reverses_line_id) REFERENCES settlement_export_lines (line_id);

    ALTER TABLE settlement_export_lines
    DROP CONSTRAINT IF EXISTS settlement_export_lines_reversal_pairing;

    ALTER TABLE settlement_export_lines
    ADD CONSTRAINT settlement_export_lines_reversal_pairing
    CHECK ((reverses_line_id IS NOT NULL) = (line_kind = 'REVERSAL'));
END
$$;

-- W3 (SPRINT-71 Step-5a cycle-1) — one-marker-per-tuple backstop for the R3
-- bare-reversal marker: at most ONE bare_reversal_not_due = TRUE row per
-- (employee, type, year) tuple. R3's "EXACTLY ONE latest reversed row carries
-- the marker" splits in two: the AT-MOST-ONE half is DB-enforced here; the
-- CROSS-ROW half ("a marker never coexists with a later active row" — the
-- Step-B anti-join would wrongly suppress a live tuple) stays FLOW-enforced in
-- 3b (the marker is terminal: no 3b operation clears it and no settle path can
-- insert past it; Slice3bSchemaConstraintTests pins the boundary) — the
-- REHIRE/recovery follow-up owns the stronger backstop. Deliberately placed
-- AFTER the guarded DO block: on a legacy DB the column exists by the time
-- this runs; on a greenfield DB it is baked into the base CREATE; on an
-- already-upgraded DB (ledger row present, the DO block short-circuits)
-- IF NOT EXISTS still lands the index — idempotent on all three paths.
CREATE UNIQUE INDEX IF NOT EXISTS idx_vacation_settlements_bare_reversal_marker
    ON vacation_settlements (employee_id, entitlement_type, entitlement_year)
    WHERE bare_reversal_not_due;
-- S71-SLICE3B-SEGMENT-END

-- =========================================================================
-- SPRINT 79 / ADR-033 slice 4 — §22 feriehindring schema upgrade.
--   The greenfield CREATE TABLE above bakes the slice-4 columns + CHECKs; this
--   schema_migrations-guarded block carries the EXISTING-table ALTERs for a
--   pre-S79 database (the s71-slice3b / s70-employment-end-date guard pattern,
--   3-path idempotent). Ordering discipline (SPRINT-71 W1): the additive
--   defaulted/nullable COLUMNS land first (existing rows stay valid —
--   feriehindring_transfer_days backfills 0, feriehindring_reason backfills
--   NULL), then the CHECKs (DROP IF EXISTS + re-ADD). Every widened CHECK admits
--   every row its predecessor admitted (a pure superset — the S71 WAIVED
--   precedent), so no remediation UPDATE is needed and no intermediate state
--   violates a constraint. On a greenfield DB this block still runs once: the
--   ADD COLUMN IF NOT EXISTS calls no-op and the DROP/re-ADD constraint pairs
--   recreate the identical baked-in constraints — convergent.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s79-feriehindring-schema', 'ADR-033 slice 4 (SPRINT-79 R4/R5): §22 feriehindring on vacation_settlements — feriehindring_transfer_days NUMERIC(6,2) NOT NULL DEFAULT 0 (the §22 days rescued from the §34 forfeiture bucket into next year, separately-capped ≤4 weeks/20 days) + feriehindring_reason TEXT NULL (durable impediment rationale; queryable mirror of the FeriehindringTransferred event field). review_disposition CHECK widened with FERIEHINDRING (strict superset of the S71 FORFEIT/DEFER/MODREGNING/WAIVED set). disposition-state CHECK widened so FERIEHINDRING joins the RESOLVED group (rides SETTLED, survives on REVERSED). nonneg_buckets CHECK extended with feriehindring_transfer_days >= 0 (defence-in-depth: the resolve handler sets forfeit_days := forfeit_days - impeded, so a negative residual is rejected; NO feriehindring_transfer_days <= forfeit_days CHECK — that would reject a FULL rescue). New vacation_settlements_feriehindring_paired CHECK: feriehindring_reason IS NOT NULL IFF review_disposition = FERIEHINDRING (a FERIEHINDRING row MUST record its reason) + feriehindring_transfer_days > 0 permitted only under FERIEHINDRING. All additive/widened — every pre-S79 row stays valid, no remediation.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- ── Columns first (additive: defaulted / nullable) ─────────────────────
    -- Legacy rows backfill feriehindring_transfer_days=0 + feriehindring_reason=
    -- NULL, which every CHECK below admits (no pre-S79 row carries FERIEHINDRING).
    ALTER TABLE vacation_settlements
    ADD COLUMN IF NOT EXISTS feriehindring_transfer_days NUMERIC(6,2) NOT NULL DEFAULT 0;

    ALTER TABLE vacation_settlements
    ADD COLUMN IF NOT EXISTS feriehindring_reason TEXT NULL;

    -- review_disposition value set widened with FERIEHINDRING. The S71 form is
    -- already the pinned NAMED constraint; DROP it and re-ADD the widened named
    -- form (the S71 7100 convention). Strict superset — every legacy disposition
    -- (NULL / FORFEIT / DEFER / MODREGNING / WAIVED) still validates.
    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_review_disposition;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_review_disposition
    CHECK (
        review_disposition IS NULL
        OR review_disposition IN ('FORFEIT', 'DEFER', 'MODREGNING', 'WAIVED', 'FERIEHINDRING')
    );

    -- Disposition-state coupling widened: FERIEHINDRING joins the RESOLVED group
    -- (FORFEIT/MODREGNING/WAIVED) — it resolves a deferred §22 impediment, so it
    -- rides SETTLED and must remain valid if later REVERSED, never PENDING_REVIEW.
    -- Superset of the S71 form: every legacy (disposition, state) pair still passes.
    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_disposition_state;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_disposition_state
    CHECK (
        review_disposition IS NULL
        OR (review_disposition = 'DEFER' AND settlement_state IN ('PENDING_REVIEW', 'REVERSED'))
        OR (review_disposition IN ('FORFEIT', 'MODREGNING', 'WAIVED', 'FERIEHINDRING') AND settlement_state <> 'PENDING_REVIEW')
    );

    -- nonneg_buckets extended with feriehindring_transfer_days >= 0. Superset:
    -- legacy rows carry the column DEFAULT 0, which satisfies the new conjunct.
    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_nonneg_buckets;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_nonneg_buckets
    CHECK (
        transfer_days >= 0 AND payout_days >= 0 AND forfeit_days >= 0
        AND feriehindring_transfer_days >= 0
    );

    -- New paired CHECK (separate from claim_disposition_paired — NOT overloaded).
    -- feriehindring_reason IS NOT NULL IFF FERIEHINDRING (a FERIEHINDRING row MUST
    -- record its reason; a reason without FERIEHINDRING is meaningless), AND a
    -- positive feriehindring_transfer_days is permitted only under FERIEHINDRING
    -- (one-way: a FERIEHINDRING row MAY rescue 0 days). Legacy rows hold reason
    -- NULL + days 0 + a non-FERIEHINDRING disposition → both clauses hold.
    ALTER TABLE vacation_settlements
    DROP CONSTRAINT IF EXISTS vacation_settlements_feriehindring_paired;

    ALTER TABLE vacation_settlements
    ADD CONSTRAINT vacation_settlements_feriehindring_paired
    CHECK (
        (feriehindring_reason IS NOT NULL)
        = (review_disposition IS NOT NULL AND review_disposition = 'FERIEHINDRING')
        AND (
            feriehindring_transfer_days = 0
            OR (review_disposition IS NOT NULL AND review_disposition = 'FERIEHINDRING')
        )
    );
END
$$;

-- =========================================================================
-- SPRINT 71 / TASK-7105 — settlement_payroll_inbox composite-key migration
--   (SPRINT-71 R7) + the §26 termination-payout wage-type seed (R11).
--
-- (1) Inbox PK (source_event_id) → (source_event_id, bucket). The S71
--     SettlementReversed consumer compensates EVERY staged bucket of a reversed
--     settlement row — one checkpoint per (event, bucket), all in ONE tx — so
--     the S69 single-column PK can no longer hold. R7 migration order, VERBATIM:
--       0. PRE-FLIGHT validate-or-abort (SPRINT-71 Step-5a cycle-1 W1): the
--          poison discriminator below relies on a writer CONVENTION the S69
--          schema never ENFORCED (every identity column independently nullable,
--          no poison-shape CHECK) — so FIRST every NULL-bucket row is validated
--          to be EITHER all-identity-NULL (the canonical poison shape) OR
--          fully-identity-populated (the canonical normal shape); ANY hybrid
--          row RAISEs EXCEPTION naming the offending source_event_id(s) and the
--          whole block (ledger row included) rolls back for manual remediation
--          — fail-closed beats silent misclassification;
--       1. backfill poison NULL buckets → the '_EVENT' sentinel (poison rows are
--          the ONLY rows whose identity columns are NULL — S69 Step-7a FIX 1);
--       2. backfill any remaining NULL-bucket row → 'AUTO_PAYOUT_24' (defensive:
--          every S69-era normal row already carries the §24 bucket — the §24
--          emitter was the sole writer — but the rule is pinned, not assumed);
--       3. bucket SET NOT NULL;
--       4. drop the old single-column PK;
--       5. add the composite PK (source_event_id, bucket) under the SAME pinned
--          name, so greenfield and legacy converge;
--     plus the processing_status CHECK widened with SKIPPED_VOIDED (the R6/R9
--     under-lock voided-skip terminal; drop the S69 inline auto-name AND the
--     pinned name, re-ADD the pinned name — the 7100 convention; the widened
--     set is a strict superset, so legacy rows validate with no remediation).
--
-- (2) R11 seed: ONE new time_type VACATION_TERMINATION_PAYOUT → the placeholder
--     sentinel SLS_TBD_S26 (Ferielov §26 stk.1 payout efter anmodning), exactly
--     the s69-s24-settlement-wage-type 10-pair shape. NO §7 seeds — the
--     SLS_TBD_S7 / VACATION_TERMINATION_DEDUCTION rows are PARKED with the
--     gate-(i) waiver-only branch (the SLS-dialogue task owns them).
--
-- The S71-INBOX-SEGMENT markers fence the migration DO-block for
-- SettlementInboxMigrationTests (the Slice3bLegacyMigrationTests verbatim-
-- extraction harness pattern): the test runs THIS exact segment against a
-- reconstructed pre-S71 (S69-shape) inbox, twice. Keep the marker lines intact
-- and keep the inbox-migration DDL between them. (The seed block lives OUTSIDE
-- the markers — the migration harness's reconstructed schema has no
-- wage_type_mappings table.)
-- =========================================================================
-- S71-INBOX-SEGMENT-BEGIN
DO $$
DECLARE
    s71_hybrid_inbox_ids TEXT;
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s71-inbox-composite-bucket-key', 'ADR-033 slice 3b (SPRINT-71 TASK-7105, R7): settlement_payroll_inbox PK (source_event_id) -> (source_event_id, bucket) so one consumed event may checkpoint multiple buckets (the SettlementReversed consumer, atomic per-event multi-bucket completion). R7 order: PRE-FLIGHT validate-or-abort on every NULL-bucket row (Step-5a cycle-1 W1 — all-identity-NULL poison XOR fully-identity-populated normal; any hybrid shape aborts the whole block naming the offending source_event_ids, fail-closed); poison NULL buckets backfilled to the ''_EVENT'' sentinel (identity-NULL rows, S69 Step-7a FIX 1); remaining NULL buckets backfilled to AUTO_PAYOUT_24 (all S69-era normal rows are §24); bucket NOT NULL; old PK dropped; composite PK added under the same pinned name. processing_status CHECK widened with SKIPPED_VOIDED (R6/R9 under-lock voided-skip terminal; strict superset, no remediation). ''_EVENT'' semantics: terminal ''_EVENT'' DEAD_LETTER is event-level and covers every bucket; transient diagnostics (RETRY_PENDING) also key at ''_EVENT'' and are promoted on completion (monotonic per bucket AND event level).')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- R7 step 0 — PRE-FLIGHT validate-or-abort (SPRINT-71 Step-5a cycle-1 W1).
    -- The step-1/step-2 discriminator (employee_id IS NULL ⇒ poison) encodes a
    -- writer CONVENTION the S69 schema never enforced. Validate it BEFORE
    -- classifying: every NULL-bucket row must be EITHER all-identity-NULL (the
    -- canonical poison shape) OR fully-identity-populated (the canonical normal
    -- shape). Any hybrid row aborts the migration loudly (the exception rolls
    -- back the ENTIRE block, ledger row included — nothing is mutated) for
    -- manual remediation; fail-closed beats silent misclassification.
    SELECT string_agg(source_event_id::text, ', ' ORDER BY source_event_id)
      INTO s71_hybrid_inbox_ids
      FROM settlement_payroll_inbox
     WHERE bucket IS NULL
       AND NOT (
                (employee_id IS NULL AND entitlement_type IS NULL
                 AND entitlement_year IS NULL AND sequence IS NULL)
             OR (employee_id IS NOT NULL AND entitlement_type IS NOT NULL
                 AND entitlement_year IS NOT NULL AND sequence IS NOT NULL)
           );
    IF s71_hybrid_inbox_ids IS NOT NULL THEN
        RAISE EXCEPTION 's71-inbox-composite-bucket-key pre-flight: settlement_payroll_inbox holds NULL-bucket row(s) in a HYBRID identity shape (neither the all-identity-NULL poison shape nor the fully-identity-populated normal shape) - refusing to classify them; manually remediate source_event_id(s): %', s71_hybrid_inbox_ids;
    END IF;

    -- R7 step 1: poison/parse-failure rows (the ONLY rows with NULL identity
    -- columns) move from bucket NULL to the '_EVENT' sentinel.
    UPDATE settlement_payroll_inbox
       SET bucket = '_EVENT', updated_at = NOW()
     WHERE bucket IS NULL AND employee_id IS NULL;

    -- R7 step 2: any remaining NULL-bucket row is an S69-era normal row — the
    -- §24 emitter was the sole S69 writer, so the §24 bucket is the backfill.
    UPDATE settlement_payroll_inbox
       SET bucket = 'AUTO_PAYOUT_24', updated_at = NOW()
     WHERE bucket IS NULL;

    -- R7 step 3 (no-op on greenfield where the base CREATE already pins it).
    ALTER TABLE settlement_payroll_inbox
    ALTER COLUMN bucket SET NOT NULL;

    -- R7 steps 4+5: the PK swap. Same pinned constraint name on both paths
    -- (greenfield re-creates the identical composite PK — convergent; no FK
    -- references this PK, so the drop is dependency-free). Uniqueness of the
    -- new key is guaranteed (the old key was source_event_id alone).
    ALTER TABLE settlement_payroll_inbox
    DROP CONSTRAINT IF EXISTS settlement_payroll_inbox_pkey;

    ALTER TABLE settlement_payroll_inbox
    ADD CONSTRAINT settlement_payroll_inbox_pkey PRIMARY KEY (source_event_id, bucket);

    -- processing_status CHECK widened with SKIPPED_VOIDED. The S69 base CREATE
    -- carried it as an INLINE column CHECK (auto-named
    -- settlement_payroll_inbox_processing_status_check on a legacy DB); the S71
    -- greenfield CREATE bakes the widened NAMED form. DROP both forms, re-ADD
    -- the named widened form — both paths converge on the pinned name.
    ALTER TABLE settlement_payroll_inbox
    DROP CONSTRAINT IF EXISTS settlement_payroll_inbox_processing_status_check;

    ALTER TABLE settlement_payroll_inbox
    DROP CONSTRAINT IF EXISTS settlement_payroll_inbox_processing_status;

    ALTER TABLE settlement_payroll_inbox
    ADD CONSTRAINT settlement_payroll_inbox_processing_status
    CHECK (processing_status IN ('RETRY_PENDING', 'PROCESSED', 'SKIPPED_RECONCILED', 'SKIPPED_VOIDED', 'DEAD_LETTER'));
END
$$;
-- S71-INBOX-SEGMENT-END

-- =========================================================================
-- S71 / TASK-7105 — §26 termination vacation-payout wage-type mapping
--   (SPRINT-71 R11; ADR-033 slice 3b). The settlement_export_lines.wage_type
--   for a TERMINATION_PAYOUT_26 bucket resolves through wage_type_mappings on
--   the new time_type VACATION_TERMINATION_PAYOUT. The resolved lønart is a
--   PLACEHOLDER sentinel (SLS_TBD_S26) — the real SLS code AND the line format
--   are UNVERIFIED, deferred to the SLS-dialogue task. The existing outbound
--   delivery guard (PayrollExportService, the SLS_TBD_ prefix refusal) already
--   rejects it unconditionally — the 3b deliverable is coverage TESTS, not new
--   guard code (R11). Swapping the real code in later is a one-row ADR-020
--   effective-dated change (the S69 owner-insight precedent).
--
-- ADR-020 versioned natural key + coverage: position = '' (national; the §26
--   payout is statutory, not institution-varying), effective_from 2020-01-01
--   open row, the EXACT s69-s24-settlement-wage-type 10-pair matrix
--   {AC, HK, PROSA, AC_RESEARCH, AC_TEACHING} × {OK24, OK26}.
--
-- NO §7 rows: SLS_TBD_S7 / VACATION_TERMINATION_DEDUCTION are PARKED with the
--   gate-(i) waiver-only branch (the SLS answer determines the payload/lønart
--   shape) — seeding them now would bake an unverified contract.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s71-s26-termination-wage-type', 'ADR-033 slice 3b (SPRINT-71 R11) — §26 VACATION_TERMINATION_PAYOUT -> placeholder SLS_TBD_S26, ADR-020 versioned (effective-dated open row), position '''' national, covering the s69-s24 10-pair agreement/OK matrix {AC,HK,PROSA,AC_RESEARCH,AC_TEACHING}x{OK24,OK26}; sentinel refused by the existing SLS_TBD_ outbound delivery guard (coverage tests, no new guard code); real SLS code+line format deferred to SLS dialogue (D1 money-free, the line carries a day-count). NO SLS_TBD_S7 seeds — the §7 verb is PARKED per the gate-(i) waiver-only branch.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, description, effective_from) VALUES
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK24', 'AC',          '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK24', 'HK',          '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK24', 'PROSA',       '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK24', 'AC_RESEARCH', '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK24', 'AC_TEACHING', '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK26', 'AC',          '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK26', 'HK',          '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK26', 'PROSA',       '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK26', 'AC_RESEARCH', '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01'),
        ('VACATION_TERMINATION_PAYOUT', 'SLS_TBD_S26', 'OK26', 'AC_TEACHING', '', 'PLACEHOLDER - §26 termination vacation payout efter anmodning (Ferielov §26 stk.1); real SLS code TBD via SLS dialogue', '2020-01-01')
    ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;
END
$$;

-- =========================================================================
-- S80 / TASK-8003 — §15 stk.2/§17 særlige-feriedage godtgørelse wage-type
--   mapping (SPRINT-80 R7; ADR-033 slice 2). The settlement_export_lines.wage_type
--   for a GODTGOERELSE_S15S17 bucket resolves through wage_type_mappings on the
--   NEW time_type SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT. The resolved lønart is a
--   PLACEHOLDER sentinel (SLS_TBD_S15S17) — the real SLS code AND the line format
--   are UNVERIFIED, deferred to the SLS-dialogue task. The existing outbound
--   delivery guard (PayrollExportService, the SLS_TBD_ prefix refusal) already
--   rejects it unconditionally — the 8003 deliverable is the consumer + coverage
--   TESTS, not new guard code. Swapping the real code in later is a one-row
--   ADR-020 effective-dated change (the S69 owner-insight precedent).
--
-- MUST NOT reuse SPECIAL_HOLIDAY_ALLOWANCE -> SLS_0570 (init.sql:261): that is
--   the CONSUMPTION lønart (a REAL deliverable code, posted when an employee TAKES
--   a særlig feriedag). The §15 stk.2/§17 godtgørelse is a DISTINCT SETTLEMENT
--   time_type — the unused-day cash payout at the 30-Apr-(Y+2) afholdelsesperiode
--   end (Cirkulære 021-24 §12 stk.2; §17 = 2½%, ≠ §10's 2,02%, ADR-033 D12). The
--   line carries only a DAY-COUNT (PayoutDays); SLS owns the 2½% rate (D1/R11/R12).
--
-- Verified SLS godtgørelse codes 5017/5027/5037 (recorded, NOT wired — the
--   sentinel ships this slice; the 8004 ADR amendment records them per the owner
--   decision "SLS = SLS_TBD_* placeholder + record the verified 5017/5027/5037").
--
-- ADR-020 versioned natural key + coverage: position = '' (national; the §15
--   stk.2/§17 godtgørelse is statutory, not institution-varying), effective_from
--   2020-01-01 open row, the EXACT s69-s24-settlement-wage-type 10-pair matrix
--   {AC, HK, PROSA, AC_RESEARCH, AC_TEACHING} × {OK24, OK26} (SPECIAL_HOLIDAY is
--   accrued under the same agreement/OK dimensions as VACATION).
--
-- schema_migrations-guarded + idempotent (the s69/s71 precedent shape): the guard
--   short-circuits on re-apply; the inner ON CONFLICT DO NOTHING is the
--   belt-and-suspenders. Greenfield + legacy converge identically.
-- =========================================================================
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s80-s15s17-godtgoerelse-wage-type', 'ADR-033 slice 2 (SPRINT-80 R7) — §15 stk.2/§17 SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT -> placeholder SLS_TBD_S15S17, ADR-020 versioned (effective-dated open row), position '''' national, covering the s69-s24 10-pair agreement/OK matrix {AC,HK,PROSA,AC_RESEARCH,AC_TEACHING}x{OK24,OK26}; sentinel refused by the existing SLS_TBD_ outbound delivery guard (consumer + coverage tests, no new guard code); the godtgørelse line carries a DAY-COUNT (D1 money-free, SLS owns the 2½% §17 rate, distinct from §10''s 2,02% D12). DISTINCT from the consumption SPECIAL_HOLIDAY_ALLOWANCE -> SLS_0570 (the real take-a-day code). Verified SLS godtgørelse codes 5017/5027/5037 recorded in the ADR, NOT wired (deferred to SLS dialogue).')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    INSERT INTO wage_type_mappings (time_type, wage_type, ok_version, agreement_code, position, description, effective_from) VALUES
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK24', 'AC',          '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK24', 'HK',          '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK24', 'PROSA',       '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK24', 'AC_RESEARCH', '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK24', 'AC_TEACHING', '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK26', 'AC',          '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK26', 'HK',          '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK26', 'PROSA',       '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK26', 'AC_RESEARCH', '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01'),
        ('SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT', 'SLS_TBD_S15S17', 'OK26', 'AC_TEACHING', '', 'PLACEHOLDER - sarlige feriedage godtgorelse (Cirkulaere 021-24 §15 stk.2/§17, 2.5%); real SLS code TBD via SLS dialogue (verified 5017/5027/5037 recorded in ADR-033)', '2020-01-01')
    ON CONFLICT (time_type, ok_version, agreement_code, position, effective_from) DO NOTHING;
END
$$;

-- =========================================================================
-- SPRINT 72 / TASK-7200 — Skema-redesign per-user row preferences (R4).
--
-- Three schema units:
--   (1) user_skema_preferences — the R4 configured-state CONTAINER. A row here
--       means the employee has explicitly configured their Skema rows; from
--       then on user_project_selections / user_absence_selections are
--       AUTHORITATIVE EVEN WHEN EMPTY. No container row → today's fallback
--       (all org projects / all filtered absence types) stays in effect.
--       Brand-new table, so the top-level CREATE TABLE IF NOT EXISTS is
--       legacy-safe by construction (the S69 settlement_payroll_inbox / S71
--       termination_payout_requests precedent).
--   (2) user_project_selections.sort_order — per-user row order for the
--       project rows. Baked inline into the base CREATE above (SPRINT 9
--       section) for greenfield; the guarded DO block below upgrades a
--       pre-S72 database and one-shot-backfills legacy rows from the matching
--       projects.sort_order so a pre-S72 employee's rows keep their familiar
--       org order on first render. Duplicate values are EXPECTED and fine —
--       readers order deterministically with ORDER BY sort_order,
--       project_code (R4); the modal's reorder writes a dense reindex.
--   (3) user_absence_selections — the per-user absence-row analog (visible
--       type + order). Same brand-new-table reasoning as (1). absence_type is
--       the TEXT code used across the system (the absence_type_visibility
--       convention) — deliberately NOT FK-bound: the absence-type catalog is
--       config/eligibility-derived, not a table. Stale selections never
--       resurrect org-hidden/ineligible types — VISIBLE = catalog ∩
--       selections is computed server-side (R4).
--
-- These are VIEW preferences, not domain state (R4): plain un-evented rows
-- per the ProjectRepository selection precedent — no event family, no audit
-- projection, no ADR-019 version column.
--
-- No supporting indexes beyond the PKs: every read path is keyed by
-- employee_id, which is user_skema_preferences' whole PK and leads
-- user_absence_selections' composite PK; user_project_selections already
-- carries idx_user_project_sel_employee.
--
-- The S72-ROW-PREFERENCES-SEGMENT markers below are extracted VERBATIM by
-- SkemaRowPreferencesLegacyMigrationTests (the S71 Slice3bLegacyMigrationTests
-- harness pattern: the test runs this exact segment against a reconstructed
-- pre-S72 schema, twice) — keep the marker lines intact and keep all S72 DDL
-- between them.
-- =========================================================================
-- S72-ROW-PREFERENCES-SEGMENT-BEGIN

-- user_skema_preferences — the R4 configured-state container. One row per
-- employee, created the first time the employee saves row preferences;
-- initialized_at records when the configured state began.
CREATE TABLE IF NOT EXISTS user_skema_preferences (
    employee_id     TEXT        PRIMARY KEY REFERENCES users(user_id),
    initialized_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- user_absence_selections — per-user visible absence rows + order. The
-- composite PK (employee_id, absence_type) is also the read path (the GET
-- reads by employee_id, the leading PK column) — no further index.
CREATE TABLE IF NOT EXISTS user_absence_selections (
    employee_id     TEXT        NOT NULL REFERENCES users(user_id),
    absence_type    TEXT        NOT NULL,
    sort_order      INT         NOT NULL DEFAULT 0,
    PRIMARY KEY (employee_id, absence_type)
);

-- schema_migrations-guarded legacy upgrade block (the s71-slice3b /
-- s70-employment-end-date guard pattern, 3-path idempotent): on a greenfield
-- DB this block runs once — the ADD COLUMN no-ops against the inline column
-- and the backfill touches zero rows (user_project_selections has no seed
-- rows); on a legacy DB it lands the column + the one-shot backfill; a re-run
-- is a ledger-guarded no-op, so the backfill can never clobber orderings the
-- employee has since chosen in the modal.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s72-skema-row-preferences-schema', 'Skema redesign (SPRINT-72 TASK-7200, R4): user_skema_preferences configured-state container (employee_id PK -> users(user_id), initialized_at) + user_project_selections.sort_order INT NOT NULL DEFAULT 0 (per-user row order; legacy rows one-shot-backfilled from the matching projects.sort_order — duplicates expected, readers tiebreak ORDER BY sort_order, project_code) + user_absence_selections (employee_id -> users(user_id), absence_type, sort_order; PK (employee_id, absence_type)). View preferences, not domain state: plain un-evented rows per the ProjectRepository selection precedent (no event family, no audit projection, no ADR-019 version). The two new tables are created by the top-level CREATE TABLE IF NOT EXISTS (legacy-safe by construction); this block carries the EXISTING-table ALTER + the one-shot backfill for pre-S72 databases.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Additive defaulted column — every existing reader/writer is unaffected
    -- (the TASK-7200 caller census: the explicit-column INSERT in
    -- ProjectRepository.AddSelectionAsync takes the DEFAULT; the SELECT/JOIN/
    -- DELETE sites never reference the new column).
    ALTER TABLE user_project_selections
    ADD COLUMN IF NOT EXISTS sort_order INT NOT NULL DEFAULT 0;

    -- One-shot legacy backfill: seed each selection's per-user order from the
    -- org-level projects.sort_order. Duplicates are expected (selected
    -- projects may share an org sort_order) — reads tiebreak deterministically
    -- per R4. Ledger-guarded: runs exactly once, never on re-apply.
    UPDATE user_project_selections ups
       SET sort_order = p.sort_order
      FROM projects p
     WHERE p.project_id = ups.project_id;
END
$$;
-- S72-ROW-PREFERENCES-SEGMENT-END

-- =========================================================================
-- S74 / ADR-027 Phase 5 — Medarbejder administration backend foundations
--   employee_profiles.enhed_label: free-text display label (additive, display-only).
--     Rides the EXISTING ADR-022 temporal profile versioning — a label change
--     SUPERSEDES the live profile row exactly like position/part_time_fraction do;
--     it is NOT a new event family and is INERT for rules/payroll. Additive,
--     NULL backfill (FE shows the primary_org name when null).
--   manager_vikar: approver-owned vikar (covers current+future reports); replaces
--     the per-report SELF_DELEGATION ACTING fan-out as the self-delegation storage.
--     Table DDL only this sprint (TASK-7400) — the repo/events/resolver land in
--     TASK-7401. The one-time migration below closes any existing OPEN
--     SELF_DELEGATION ACTING rows and projects them into manager_vikar (no-op on a
--     greenfield DB; idempotent + ledger-guarded for legacy DBs).
--   ALTER-in-segment convention (S49/S50/S51): the base employee_profiles CREATE
--   (init.sql ~485) is NOT touched, so greenfield + legacy both converge here.
-- =========================================================================

-- (1) [S103 / ADR-038 D9] enhed_label column REMOVED — the enheder/enhed_label model is
--     replaced by `units` (greenfield reseed). The base employee_profiles CREATE never had
--     this column; the additive ALTER is dropped. EmployeeProfile* EnhedLabel cutover = S103
--     TASK-10304.

-- (2) manager_vikar table (R2) — DDL only (TASK-7400); repo/events/resolver = TASK-7401.
--   absent_approver_id: the manager who is away (the vikar acts on their behalf).
--   vikar_user_id:      the stand-in approver (covers absent_approver_id's CURRENT
--                       + FUTURE reports automatically — the resolver consults this).
--   until_date:         INCLUSIVE "til og med" — the vikar is effective THROUGH this
--                       date; expiry closes it the day AFTER (the R4a inclusive fix,
--                       owned by TASK-7401's DelegationExpiryService cutover).
--   reason:             FERIE / SYGDOM / ORLOV / TJENESTEREJSE / ANDET (by-construction
--                       CHECK, not by-seed — the S68-B1 lesson).
--   organisation_id:   the styrelse/ministry tree boundary (ADR-027), mirrors
--                       reporting_lines.organisation_id.
--   effective_to:       close marker; NULL = active. Partial-unique below enforces
--                       AT MOST ONE active vikar per absent_approver_id by construction.
--   CHECK (absent_approver_id <> vikar_user_id): an approver cannot vikar for themselves.
CREATE TABLE IF NOT EXISTS manager_vikar (
    vikar_id            UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    absent_approver_id  TEXT        NOT NULL REFERENCES users(user_id),
    vikar_user_id       TEXT        NOT NULL REFERENCES users(user_id),
    until_date          DATE        NOT NULL,   -- INCLUSIVE "til og med"
    reason              TEXT        NOT NULL CHECK (reason IN ('FERIE','SYGDOM','ORLOV','TJENESTEREJSE','ANDET')),
    organisation_id     TEXT        NOT NULL REFERENCES organizations(org_id),
    version             BIGINT      NOT NULL DEFAULT 1,
    created_by          TEXT        NOT NULL,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    effective_to        DATE        NULL,        -- close marker (NULL = active)
    CHECK (absent_approver_id <> vikar_user_id)
);

-- At most one ACTIVE vikar per absent approver (one stand-in at a time). Partial-
-- unique on the close marker — the active-vikar invariant is enforced by the DB,
-- not the application (R2, by-construction).
CREATE UNIQUE INDEX IF NOT EXISTS uq_manager_vikar_active
    ON manager_vikar (absent_approver_id)
    WHERE effective_to IS NULL;

-- Reverse lookup: "which active vikar rows name THIS user as the stand-in?" — used
-- by the R10 delete-closure (TASK-7403) when the vikar_user is removed from the tree.
-- The absent_approver_id active lookup is already covered by uq_manager_vikar_active.
CREATE INDEX IF NOT EXISTS idx_manager_vikar_vikar
    ON manager_vikar (vikar_user_id)
    WHERE effective_to IS NULL;

-- (3) SELF_DELEGATION → manager_vikar migration (R4). It projects each distinct
--   delegating group into ONE manager_vikar row and closes the per-report ACTING
--   fan-out. Idempotent: skips a group that already has an active manager_vikar row
--   (so a re-apply never double-inserts), and ledger-guarded so it runs at most once.
--   The contract-stable endpoints + the go-forward ManagerVikarCreated/Ended event
--   family are TASK-7401's concern — this segment only moves the legacy STORAGE.
--
--   S142 / TASK-14208 CORRECTION — this block used to claim "on a greenfield DB this
--   is a no-op (no open SELF_DELEGATION ACTING rows exist)". THAT WAS FALSE, and it
--   misled at least one careful reviewer into concluding the CURRENT_DATE below could
--   never execute. The S52 seed above (search for the reporting_lines INSERT carrying
--   'emp005','ladm01','STY02','ACTING',…,'SELF_DELEGATION','mgr01','2026-07-01')
--   supplies no effective_to, so that column is NULL, and BOTH statements in this
--   block match it on EVERY greenfield database: the INSERT projects one manager_vikar
--   row for mgr01, and the UPDATE closes the emp005 ACTING row (effective_to stamped,
--   version 1 → 2). SelfDelegationCloseZoneTests pins exactly that, so the claim
--   cannot silently come back.
--
--   DATE ZONE (S142 / TASK-14208, owner ruling OQ-8). The close-stamp below is a
--   BUSINESS date, and every user of this system is Danish. CURRENT_DATE would have
--   been evaluated by the POSTGRES SERVER in whatever zone its container happens to
--   run — a day nobody can see, set or test. It is now derived explicitly through
--   Europe/Copenhagen (DST-aware: CET in winter, CEST in summer), which is the same
--   calendar day the application computes via SharedKernel CopenhagenBusinessDate.
--   Instants (created_at/updated_at/audit/outbox) stay UTC and are untouched.
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s74-medarbejder-admin-foundations', 'ADR-027 Phase 5 (SPRINT-74 TASK-7400): employee_profiles.enhed_label TEXT NULL (additive display-only label; rides ADR-022 temporal profile versioning, no new event family, inert for rules/payroll) + manager_vikar table (approver-owned vikar: vikar_id PK, absent_approver_id/vikar_user_id -> users, until_date INCLUSIVE, reason CHECK {FERIE,SYGDOM,ORLOV,TJENESTEREJSE,ANDET}, organisation_id -> organizations, version, created_by, created_at, effective_to close-marker; partial-unique uq_manager_vikar_active one-active-per-approver; idx_manager_vikar_vikar reverse lookup; CHECK absent<>vikar) + one-time SELF_DELEGATION ACTING -> manager_vikar projection/close migration (FIRES on greenfield: closes the seeded emp005 SELF_DELEGATION line, idempotent legacy remediation). Table DDL + column only this task; repo/events/resolver = TASK-7401.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        -- Ledger row already present → this segment has run; do NOT re-project.
        RETURN;
    END IF;

    -- ONE manager_vikar row per delegating manager (= created_by). A self-delegation
    -- POST fans out per-report ACTING rows that all share one delegating manager,
    -- one stand-in (manager_id) and one scheduled_expiry, so the natural group is the
    -- delegating manager. DISTINCT ON (created_by) collapses the per-report fan-out
    -- to one row and — critically — guarantees AT MOST ONE row per absent_approver_id
    -- even if legacy data somehow carried divergent expiries/stand-ins for the same
    -- manager (picking the latest scheduled_expiry, then the stand-in/tree of that
    -- chosen row): the partial-unique uq_manager_vikar_active cannot be violated by
    -- construction, not by trusting the seed shape (the S68-B1 lesson). The NOT EXISTS
    -- guard makes a partial re-run idempotent even if the ledger row were ever cleared.
    INSERT INTO manager_vikar (
        absent_approver_id, vikar_user_id, until_date, reason,
        organisation_id, version, created_by, effective_to)
    SELECT DISTINCT ON (rl.created_by)
        rl.created_by, rl.manager_id, rl.scheduled_expiry, 'ANDET',
        rl.organisation_id, 1, rl.created_by, NULL
    FROM reporting_lines rl
    WHERE rl.source = 'SELF_DELEGATION'
      AND rl.relationship = 'ACTING'
      AND rl.effective_to IS NULL
      AND rl.scheduled_expiry IS NOT NULL
      AND NOT EXISTS (
          SELECT 1 FROM manager_vikar mv
          WHERE mv.absent_approver_id = rl.created_by
            AND mv.effective_to IS NULL)
    ORDER BY rl.created_by, rl.scheduled_expiry DESC;

    -- Close the projected per-report SELF_DELEGATION ACTING rows (storage swap; the
    -- contract-stable endpoints re-derive delegatedEmployees[] dynamically in 7401).
    -- S142 / TASK-14208 (OQ-8): the close-stamp is the DANISH calendar day, not the
    -- server's. NOW() is a timestamptz instant; AT TIME ZONE 'Europe/Copenhagen'
    -- reads that instant as Copenhagen wall-clock time (DST-aware), and ::date takes
    -- its calendar day. Replaces CURRENT_DATE, which silently used the container's zone.
    UPDATE reporting_lines
       SET effective_to = (NOW() AT TIME ZONE 'Europe/Copenhagen')::date,
           version = version + 1
     WHERE source = 'SELF_DELEGATION'
       AND relationship = 'ACTING'
       AND effective_to IS NULL;
END
$$;

-- (4) S74-7404 R11a — supporting index for the per-styrelse period-status projection
--   (GetPeriodStatusProjectionForTreeAsync). That read finds, per employee, the GREATEST
--   period_end strictly before today — a DISTINCT ON (employee_id) ... ORDER BY employee_id,
--   period_end DESC over every employee in the styrelse subtree. The existing indexes do NOT
--   serve it: idx_approval_employee (employee_id) lacks the period_end ordering (forces a
--   per-employee sort), and idx_approval_period (period_start, period_end) is not keyed on
--   employee_id. A composite (employee_id, period_end DESC) lets the planner walk the latest
--   closed period per employee directly. Additive, legacy-guarded (IF NOT EXISTS), matching the
--   S74 ALTER-in-segment convention; greenfield + legacy converge here.
CREATE INDEX IF NOT EXISTS idx_approval_employee_period_end
    ON approval_periods (employee_id, period_end DESC);
-- S74-MEDARBEJDER-ADMIN-SEGMENT-END

-- =========================================================================
-- S92 / ADR-035 — enhed_label for the AFDELING-collapse moved users.
--   DELIBERATELY NOT pre-seeded here. employee_profiles is an event-sourced
--   projection (ADR-022/ADR-018 D13); pre-seeding projection rows in init.sql
--   without their EmployeeProfileCreated outbox events breaks event-sourcing
--   integrity (the projection could not be rebuilt from the event log) and the
--   established EmployeeProfileSeeder pattern (which emits the events). P3
--   (event-sourcing) outranks the cosmetic baseline label (P9), so the 9 moved
--   users get a NULL-enhed_label default profile via the seeder like everyone
--   else (the FE shows primary_org_name when enhed_label IS NULL, per ADR-022).
--   The DEMO seed (99-demo-seed.sql, dev-tooling) carries realistic enhed labels.
-- =========================================================================

-- =========================================================================
-- S85 / TASK-8501 — role_assignments privilege-escalation CHECK backstop
--   (legacy-upgrade path; the greenfield CREATE TABLE above already carries both
--    CONSTRAINTs). `CREATE TABLE IF NOT EXISTS` skips an existing role_assignments
--    table on upgrade, so the two CHECKs would never land on a legacy DB without
--    this explicit ALTER. Both are additive and pre-validated against all 3,827
--    live rows (baseline seed + demo): 0 violations.
--      (i)  shape: (scope_type = 'GLOBAL') = (org_id IS NULL)
--      (ii) role↔scope: role_id <> 'GLOBAL_ADMIN' OR scope_type = 'GLOBAL'
--   Idempotent: DROP CONSTRAINT IF EXISTS then ADD (the project ALTER-in-DO-block
--   convention). The ALTERs run UNCONDITIONALLY (outside the ledger guard) so they
--   also repair a DB that ran a pre-S85 init.sql; the ledger row bounds future
--   one-shot work for this migration.
-- =========================================================================
DO $$
BEGIN
    ALTER TABLE role_assignments
    DROP CONSTRAINT IF EXISTS role_assignments_global_scope_shape;
    ALTER TABLE role_assignments
    ADD CONSTRAINT role_assignments_global_scope_shape
    CHECK ((scope_type = 'GLOBAL') = (org_id IS NULL));

    ALTER TABLE role_assignments
    DROP CONSTRAINT IF EXISTS role_assignments_global_admin_requires_global;
    ALTER TABLE role_assignments
    ADD CONSTRAINT role_assignments_global_admin_requires_global
    CHECK (role_id <> 'GLOBAL_ADMIN' OR scope_type = 'GLOBAL');

    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s85-role-assignments-escalation-checks', 'S85/TASK-8501 (P7): additive role_assignments CHECKs — (i) (scope_type=GLOBAL)=(org_id IS NULL) shape backstop; (ii) role_id<>GLOBAL_ADMIN OR scope_type=GLOBAL role-scope coupling. Defense-in-depth on the grant privilege-escalation closed in AdminEndpoints.cs. Pre-validated 0 violations on 3,827 live rows.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Future one-shot work for this migration goes here (none today — the ALTERs
    -- above are the entire migration body, lifted out of the guard for repair
    -- idempotency).
END
$$;

-- =========================================================================
-- S90 / TASK-9001 — payroll_export_records (the per-(employee, year, month)
--   payroll-export LOCK + corrections MANIFEST + duplicate-export IDEMPOTENCY).
--   ADR-034 (payroll-export lock). REGULAR MONTHLY TIME — this is DELIBERATELY
--   NOT a settlement table (settlement_export_lines above is the ADR-033 ferie
--   §-payout staging; this row is the normal /calculate-and-export handoff fact).
--
--   The row's EXISTENCE per (employee_id, year, month) == "sent to payroll":
--     - LOCK: the Backend reopen handler does a read-only cross-context lookup
--       (OQ-A); present → 409 corrections-only for ALL roles (OQ-2). The Payroll
--       service is the SOLE writer; the Backend NEVER writes this table.
--     - IDEMPOTENCY: UNIQUE (employee_id, year, month) (OQ-B). A repeat with the
--       same lines as current_effective_lines (all but the calculation's id)
--       and the same flex → no-op return; otherwise 409 "already exported, use
--       a correction". content_hash is not compared here: HR's worklist reads
--       it to see whether a month's lines were replaced.
--     - MANIFEST: original_lines is the immutable first-export manifest;
--       current_effective_lines is updated when a correction export commits (B3)
--       so a 2nd correction diffs against the CURRENT baseline, not the original
--       (no double-count). /recalculate retrieves PreviousExportLines from here
--       (TASK-9004) instead of the caller supplying it.
--
--   period_id is NULLABLE: the raw /export + /export-period endpoints bypass
--   approval and may carry no approval period. source records the originating
--   endpoint (CALCULATE_AND_EXPORT default; EXPORT / EXPORT_PERIOD for the raw
--   paths). exported_at is the COMMIT-time lock instant (OQ-1). The row is
--   written ATOMICALLY in the refactored export tx in TASK-9002 — TASK-9001
--   establishes the schema + event + audit mapper only (NO emit site yet).
--   Greenfield only — no production data.
-- =========================================================================
-- S146 flex ledger, in plain language. Each paid month now records its flex
-- balance on its export record: what the month opened at (opening_balance),
-- what it closed at (closing_balance) and where the opening came from
-- (balance_provenance: LEDGER_START = the employee's first ledger month,
-- CHAINED = the previous month's closing, REHIRE = a new employment spell).
-- This replaces the unused flex_balance_snapshots table, which is dropped.
--   - ALL OR NOTHING: a raw export (or a record written before the ledger) has
--     the three balance columns AND every flex_* column below NULL; a ledger
--     record has the three balance columns set, plus a cap state and the
--     membership stretches. Both are enforced by the named CHECK
--     payroll_export_records_balances_paired, which also holds these rules:
--       * flex_cap_state is one of NO_CAP_CONFIGURED, WITHIN_CAP, FORFEITED,
--         PAID_1_1, EXCEPTION, OFF_SCHEME. EXCEPTION (ADR-043 D6) names the
--         month-end cap test of a month holding a manager's exception
--         (flex_cap_exceptions) where that test would have removed hours above
--         the plus cap and removed none.
--       * FORFEITED and PAID_1_1 mean flex_cap_removed_hours > 0. EXCEPTION may
--         also carry flex_cap_removed_hours > 0: an earlier cap test of the
--         month, just before an exit, is not changed by the exception and may
--         have removed hours (owner answer OQ-W2e-1 = (b)).
--       * flex_cap_removed_hours and flex_daily_cap_excess_hours are set (0 when
--         nothing was removed or left out) on every ledger record.
--       * the four exit columns (kind, date, forfeited hours, deficit hours) are
--         all NULL (the month had no exit) or all set; kind is LEAVER or
--         LEFT_SCHEME and names the month's LAST exit, the two sums add up every
--         exit of the month. The exit date lies in the record's month.
--       * a LEAVER month closes at 0, and so does a LEFT_SCHEME month whose exit
--         is dated the month's last day.
--       * a month that ends in an exit (LEAVER, or an exit on the month's last
--         day) has no month-end cap test, so flex_minus_cap_breach_hours is NULL.
--       * OFF_SCHEME (no day of the month on the scheme) opens and closes at 0,
--         removes and excludes 0 hours, and has no exit.
--       * flex_membership_stretches matches the format below.
--     A partial row would be a balance with no stated origin, or an outcome the
--     engine never produced.
--   - NO UNTRACKED: UNTRACKED is a calculation-result state, never stored; the
--     CHECK refuses it.
--   - NO SCALE: NUMERIC without precision/scale, so a stored balance compares
--     exactly with the rule engine's decimal (no silent rounding).
--   - THE HOUR COLUMNS are never negative. flex_cap_removed_hours (summed over
--     every cap test of the month, forfeited or paid 1:1) and
--     flex_daily_cap_excess_hours (worked hours a daily cap left out) are 0, not
--     NULL, on a ledger record. flex_minus_cap_breach_hours is
--     NULL when no month-end cap test ran or no minus cap is set, and 0 when the
--     test ran within the cap. The two exit sums are NULL when there was no exit.
--   - flex_membership_stretches is readable text, ONE spelling per history: the
--     month's flex membership as MAXIMAL runs (adjacent days with the same state
--     are always one run), each `<first day>..<last day> ON` or `OFF`, in date
--     order. A single-day run is written `d..d`. Dates are yyyy-MM-dd (Gregorian,
--     culture-invariant), both ends inclusive; exactly one space before ON or
--     OFF; runs are joined by "; " with no leading or trailing separator or
--     whitespace. The runs cover the month's calendar days plus the day after,
--     from resolved membership only (an unset membership counts as ON), never
--     from employment dates. The CHECK enforces the shape (an anchored regular
--     expression), not maximality or the covered dates.
--     Example: `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF;
--     2026-02-20..2026-03-01 ON`; a month wholly on the scheme is one run, e.g.
--     `2026-06-01..2026-07-01 ON`. A later stale-month check compares this text
--     with today's membership history.
-- Pre-S146 databases are reseeded, not upgraded; the S146-FLEX-LEDGER-SEGMENT
-- at the end of this file carries the same DDL for a re-run of init.sql.
CREATE TABLE IF NOT EXISTS payroll_export_records (
    export_id                UUID          PRIMARY KEY,
    period_id                UUID          NULL,         -- nullable: the raw /export endpoints bypass approval
    employee_id              TEXT          NOT NULL,
    year                     INT           NOT NULL,
    month                    INT           NOT NULL,
    exported_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    original_lines           JSONB         NOT NULL,     -- the manifest as first exported (immutable)
    current_effective_lines  JSONB         NOT NULL,     -- updated when a correction export commits (B3)
    content_hash             TEXT          NOT NULL,     -- hash of current_effective_lines, calculation ids included
    source                   TEXT          NOT NULL DEFAULT 'CALCULATE_AND_EXPORT',
    -- S146 flex ledger (see the comment block above this CREATE): the nine flex_* columns stay NULL on a raw record.
    opening_balance          NUMERIC       NULL,         -- flex balance the month opened at (no scale: exact decimal)
    closing_balance          NUMERIC       NULL,         -- flex balance the month closed at (no scale: exact decimal)
    balance_provenance       TEXT          NULL,         -- where the opening came from: LEDGER_START | CHAINED | REHIRE
    -- The flex outcome the engine decided for the month (see the comment block above this CREATE).
    flex_cap_state              TEXT          NULL,
    flex_cap_removed_hours      NUMERIC       NULL CHECK (flex_cap_removed_hours >= 0),
    flex_exit_kind              TEXT          NULL,
    flex_exit_date              DATE          NULL,
    flex_exit_forfeited_hours   NUMERIC       NULL CHECK (flex_exit_forfeited_hours >= 0),
    flex_exit_deficit_hours     NUMERIC       NULL CHECK (flex_exit_deficit_hours >= 0),
    flex_minus_cap_breach_hours NUMERIC       NULL CHECK (flex_minus_cap_breach_hours >= 0),
    flex_daily_cap_excess_hours NUMERIC       NULL CHECK (flex_daily_cap_excess_hours >= 0),
    flex_membership_stretches   TEXT          NULL,
    CONSTRAINT uq_payroll_export_employee_month UNIQUE (employee_id, year, month),
    CONSTRAINT payroll_export_records_balances_paired CHECK (
        (opening_balance IS NULL AND closing_balance IS NULL AND balance_provenance IS NULL
            AND flex_cap_state IS NULL AND flex_cap_removed_hours IS NULL
            AND flex_exit_kind IS NULL AND flex_exit_date IS NULL
            AND flex_exit_forfeited_hours IS NULL AND flex_exit_deficit_hours IS NULL
            AND flex_minus_cap_breach_hours IS NULL AND flex_daily_cap_excess_hours IS NULL
            AND flex_membership_stretches IS NULL)
        OR (opening_balance IS NOT NULL AND closing_balance IS NOT NULL AND balance_provenance IS NOT NULL
            AND balance_provenance IN ('LEDGER_START', 'CHAINED', 'REHIRE')
            AND flex_cap_state IS NOT NULL AND flex_cap_state IN ('NO_CAP_CONFIGURED', 'WITHIN_CAP', 'FORFEITED', 'PAID_1_1', 'EXCEPTION', 'OFF_SCHEME')
            AND flex_cap_removed_hours IS NOT NULL AND flex_daily_cap_excess_hours IS NOT NULL
            AND (flex_cap_state NOT IN ('FORFEITED', 'PAID_1_1') OR flex_cap_removed_hours > 0)
            AND flex_membership_stretches IS NOT NULL
            AND flex_membership_stretches ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF)(; [0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF))*$'
            AND num_nonnulls(flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours) IN (0, 4)
            AND (flex_exit_kind IS NULL OR flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME'))
            AND (flex_exit_date IS NULL
                 OR flex_exit_date BETWEEN make_date(year, month, 1) AND ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))
            AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0)
            AND (flex_exit_kind IS DISTINCT FROM 'LEFT_SCHEME'
                 OR flex_exit_date <> ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)
                 OR closing_balance = 0)
            AND (flex_cap_state <> 'OFF_SCHEME'
                 OR (opening_balance = 0 AND closing_balance = 0
                     AND flex_cap_removed_hours = 0 AND flex_daily_cap_excess_hours = 0
                     AND flex_exit_kind IS NULL))
            AND (flex_minus_cap_breach_hours IS NULL
                 OR (flex_exit_kind IS DISTINCT FROM 'LEAVER'
                     AND flex_exit_date IS DISTINCT FROM ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))))
    )
);

-- Reopen lookup path (Backend cross-context read): the lock check resolves the
-- approval period's (employee, year, month), but a period_id-keyed lookup serves
-- the direct reopen-by-period probe. Mirrors the settlement_export_lines
-- per-employee secondary index convention.
CREATE INDEX IF NOT EXISTS idx_payroll_export_records_period
    ON payroll_export_records (period_id);

-- schema_migrations ledger entry — mirrors the init.sql s69-adr033-slice1b
-- template. The `CREATE TABLE IF NOT EXISTS` + `CREATE INDEX IF NOT EXISTS`
-- above run on EVERY init.sql execution (greenfield AND a full re-run against an
-- older database — init.sql is applied in full), so they ARE the additive
-- migration for a legacy DB; the DO block records only the ledger key (documentary
-- for greenfield, a forward-compat marker if init.sql ever runs against an older
-- database).
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s90-payroll-export-lock', 'S90/TASK-9001 (ADR-034): payroll_export_records — the per-(employee_id, year, month) payroll-export lock + corrections manifest + duplicate-export idempotency. Row existence == sent to payroll (Backend reads cross-context, Payroll is sole writer); UNIQUE (employee_id, year, month) + content_hash = idempotency; original_lines immutable first-export manifest + current_effective_lines updated when a correction export commits (B3); period_id nullable (raw /export bypasses approval). Atomic write lands in TASK-9002 (this migration is schema + event + audit mapper only). Greenfield only — no production data.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;

-- Messages to payroll (ADR-034, amendment 2026-12-23), written only by the Payroll
-- service, in the transaction that records the month or its correction. A row is kept
-- after delivery. delivery_seq is taken under the employee's payroll-ledger- lock, so
-- it follows commit order per employee. body is the exact text sent: TEXT, because
-- JSONB would reformat it. The times come from the service's clock and have no default,
-- so a forgotten clock fails. employee_id has no FK, as on payroll_export_records. The
-- Backend never selects body.
CREATE TABLE IF NOT EXISTS payroll_deliveries (
    delivery_seq     BIGSERIAL    PRIMARY KEY,
    message_id       UUID         NOT NULL UNIQUE,
    kind             TEXT         NOT NULL CHECK (kind IN ('EXPORT', 'CORRECTION')),
    employee_id      TEXT         NOT NULL,
    year             INT          NOT NULL,
    month            INT          NOT NULL CHECK (month BETWEEN 1 AND 12),
    body             TEXT         NOT NULL,
    created_at       TIMESTAMPTZ  NOT NULL,
    next_attempt_at  TIMESTAMPTZ  NOT NULL,
    attempt_count    INT          NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
    last_attempt_at  TIMESTAMPTZ  NULL,
    last_status_code INT          NULL,
    last_error       TEXT         NULL,
    delivered_at     TIMESTAMPTZ  NULL
);
CREATE INDEX IF NOT EXISTS idx_payroll_deliveries_pending
    ON payroll_deliveries (employee_id, delivery_seq) WHERE delivered_at IS NULL;
CREATE INDEX IF NOT EXISTS idx_payroll_deliveries_month
    ON payroll_deliveries (employee_id, year, month);

-- The stored answer of each correction (ADR-034 D5), bound to the token, employee and
-- month it was made with: the same token gives the same answer. Needed beside
-- payroll_deliveries because a correction without lines has an answer but no message.
-- The Backend never selects answer.
CREATE TABLE IF NOT EXISTS payroll_corrections (
    correction_id     UUID         PRIMARY KEY,
    idempotency_token UUID         NOT NULL UNIQUE,
    employee_id       TEXT         NOT NULL,
    year              INT          NOT NULL,
    month             INT          NOT NULL CHECK (month BETWEEN 1 AND 12),
    answer            TEXT         NOT NULL,
    created_at        TIMESTAMPTZ  NOT NULL
);

-- =========================================================================
-- S136 / TASK-13601 — users_employment_window_check (ADR-040 D1 data-layer
--   backstop): an employment window may never END before it STARTS.
--
--   ADR-040 D1 makes the employment window a first-class domain fact — one
--   spell today, stored in users.employment_start_date /
--   employment_end_date. This CHECK is the data-layer backstop for it:
--
--     CHECK (employment_start_date IS NULL OR employment_end_date IS NULL
--            OR employment_end_date >= employment_start_date)
--
--   The two NULL disjuncts are ADR-040 D2's "NULL means UNBOUNDED" rule in
--   SQL — a NULL side always passes, so the constraint lands on existing
--   data with NO backfill (every pre-window user is NULL-unbounded by
--   construction). `>=` (not `>`): start = end is a legal ONE-DAY
--   employment — the end date is the LAST day employed, inclusive (ADR-033
--   semantics as pinned by S70 R1).
--
-- PLACEMENT (deliberate — the at-EOF S71/S85 convention, forced here): the
-- base `CREATE TABLE IF NOT EXISTS users` (L510) cannot carry this CHECK
-- inline because employment_start_date is NOT part of the base CREATE — it
-- lands via the S60 file-scope ALTER (~L2888) — and employment_end_date only
-- reaches a pre-S70 legacy DB via the guarded 's70-employment-end-date'
-- block (~L3496). This section must therefore sit AFTER both in file order.
-- The unconditional re-land ALTER below the segment must in turn sit AFTER
-- the guarded census, so a violating legacy DB always halts on the census's
-- operator-actionable RAISE, never on a raw 23514 from a bare ADD.
--
-- THE CENSUS FAILS LOUD — NO auto-repair (S136 refinement ruling, dual-lens
-- reviewed): if any existing row has employment_end_date <
-- employment_start_date, the segment RAISEs with the violating user_ids and
-- constrains NOTHING. This deliberately DEVIATES from the S73
-- remediate-before-constrain precedent: S73 had a deterministic, type-keyed
-- correction (the D-A ruling says exactly which flag a CARE_DAY row must
-- carry); an inverted employment window has none — whether the START or the
-- END boundary is the wrong one is business history only an operator can
-- know (ADR-040 D1), so a script must never choose. The RAISE rolls back
-- this DO block's own ledger INSERT, so after the operator corrects the
-- named rows a re-run executes the segment again in full (fix-then-rerun,
-- never fix-then-unstick-the-ledger).
--
-- 3-path idempotent (the house guard pattern):
--   • greenfield first apply — the census sees only the seed users above
--     (they carry no employment dates) and the reconciled S136 demo seed is
--     window-clean by construction; the named CHECK lands;
--   • legacy first apply — census over the real rows, then DROP-then-ADD
--     lands the same named CHECK (or the RAISE halts the whole apply);
--   • any re-apply — the schema_migrations ledger short-circuits; the
--     unconditional re-land ALTER below keeps the constraint present
--     build-over-build (the S85/S122 outside-the-guard repair idiom).
--
-- The S136-EMPLOYMENT-WINDOW-CHECK-SEGMENT markers are extracted VERBATIM
-- by EmploymentWindowCheckMigrationTests (the S71/S72/S73 harness pattern:
-- the test replays this exact segment against a reconstructed pre-S136
-- schema, twice, plus the violating-row RAISE path) — keep the marker lines
-- intact and keep all S136 DDL between them.
-- =========================================================================
-- S136-EMPLOYMENT-WINDOW-CHECK-SEGMENT-BEGIN
DO $$
DECLARE
    violating_count BIGINT;
    violating_ids   TEXT;
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s136-employment-window-check', 'S136/TASK-13601 (ADR-040 D1 data-layer backstop): users_employment_window_check CHECK (employment_start_date IS NULL OR employment_end_date IS NULL OR employment_end_date >= employment_start_date) — the D2 NULL-unbounded disjuncts mean NO backfill. Census FAILS LOUD with the violating user_ids BEFORE constraining (NO auto-repair — which employment boundary is wrong is operator-owned business history; deliberate deviation from the S73 remediate-before-constrain precedent, whose correction was deterministic). The RAISE rolls back the ledger row, so fix-then-rerun re-executes the segment.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Census BEFORE constraining (fail-loud — see the section comment): the
    -- predicate is the exact negation of the CHECK below.
    SELECT COUNT(*), string_agg(user_id, ', ' ORDER BY user_id)
      INTO violating_count, violating_ids
      FROM users
     WHERE employment_start_date IS NOT NULL
       AND employment_end_date   IS NOT NULL
       AND employment_end_date   <  employment_start_date;

    IF violating_count > 0 THEN
        RAISE EXCEPTION 's136-employment-window-check: % user row(s) have employment_end_date < employment_start_date (user_ids: %). Which employment boundary is wrong is business history an operator must decide (ADR-040 D1) — correct the named rows manually, then re-run; nothing was changed (this DO block, its ledger row included, rolls back with this exception).',
            violating_count, violating_ids;
    END IF;

    -- DROP-then-ADD lands the SAME named CHECK on every path (the S73/S122
    -- named-constraint idiom).
    ALTER TABLE users
    DROP CONSTRAINT IF EXISTS users_employment_window_check;

    ALTER TABLE users
    ADD CONSTRAINT users_employment_window_check
    CHECK (employment_start_date IS NULL
        OR employment_end_date IS NULL
        OR employment_end_date >= employment_start_date);
END
$$;
-- S136-EMPLOYMENT-WINDOW-CHECK-SEGMENT-END

-- Unconditional re-land (the S85/S122 outside-the-guard repair idiom): the
-- ledger short-circuits the segment on every re-apply, so this file-scope
-- DROP-then-ADD is what keeps the constraint present build-over-build — the
-- construction-enforcement form that the base users CREATE cannot carry
-- inline (employment_start_date is not part of the base CREATE; see the
-- section comment above). It sits AFTER the census segment BY DESIGN: a
-- violating legacy DB halts on the census RAISE and never reaches this ADD.
ALTER TABLE users
DROP CONSTRAINT IF EXISTS users_employment_window_check;

ALTER TABLE users
ADD CONSTRAINT users_employment_window_check
CHECK (employment_start_date IS NULL
    OR employment_end_date IS NULL
    OR employment_end_date >= employment_start_date);

-- =========================================================================
-- S137 / ADR-040 D4 (TASK-13704) — employee_profiles.employment_category:
-- the dated-category legacy upgrade (column + HISTORY-covering backfill)
--
-- WHY: ADR-040 D4 dates employment_category. The greenfield column is the
-- file-scope ADD COLUMN IF NOT EXISTS after the employee_profiles CREATE
-- (~L590). This ledger-guarded segment is what upgrades a PRE-S137 database:
-- it lands the same column, then backfills EVERY existing row — history rows
-- (effective_to IS NOT NULL) included, because idx_employee_profiles_history
-- means closed predecessors exist and each one must answer "what category
-- was this employee then?" — from the employee's LIVE users.employment_category.
--
-- Copying the LIVE value onto history rows is CORRECT, not an approximation:
-- users.employment_category has been write-once since inception (no UPDATE
-- path exists until Increment 3), so the live value IS the value that held
-- over every historical row's window. dated == live is the S137 invariant;
-- all four production INSERT paths (EmployeeProfileRepository.CreateAsync /
-- InsertLiveRowAsync, EmployeeProfileSeeder, AdminEndpoints user-create)
-- populate the column same-tx from users going forward.
--
-- NULLABLE by ruled design, NO CHECK, NO fail-loud census (deliberately
-- unlike the S136 segment above: an inverted employment window is operator-
-- owned business history, whereas a NULL category has a definitionally-
-- correct repair — the COALESCE-to-users read absorbs it). The NOT-NULL
-- tightening is Increment 3.
--
-- 3-path idempotent (the house guard pattern):
--   • greenfield first apply — the file-scope ALTER above already landed the
--     column; the ADD COLUMN no-ops and the backfill sees zero rows
--     (employee_profiles is deliberately NOT pre-seeded by init.sql — the
--     EmployeeProfileSeeder populates it at app boot, with the category);
--   • legacy first apply — ADD COLUMN lands the column, the backfill covers
--     every existing row (history + live) from users;
--   • any re-apply — the schema_migrations ledger short-circuits. Rows are
--     never overwritten: the backfill's IS NULL predicate is belt-and-
--     suspenders on top of the ledger guard.
--
-- The S137-PROFILE-CATEGORY-SEGMENT markers are extracted VERBATIM by
-- ProfileCategoryMigrationTests (the S71/S72/S73/S136 harness pattern: the
-- test replays this exact segment against a reconstructed pre-S137 schema,
-- twice) — keep the marker lines intact and keep all S137 DDL between them.
-- =========================================================================
-- S137-PROFILE-CATEGORY-SEGMENT-BEGIN
DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s137-profile-category-dating', 'S137/TASK-13704 (ADR-040 D4): employee_profiles.employment_category TEXT NULL (dated category; NULLABLE by ruled design, no CHECK — reads COALESCE to users.employment_category so a missed write degrades to the live value; NOT-NULL tightening = Increment 3) + HISTORY-covering backfill from users.employment_category over every existing row incl. closed predecessors (correct, not approximate: users'' category is write-once until Increment 3, so live == the value that held over every historical window). All four production INSERT paths populate the column same-tx from users going forward.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Lands the column on a pre-S137 database (no-op on greenfield, where the
    -- file-scope ALTER after the base CREATE already carried it).
    ALTER TABLE employee_profiles
    ADD COLUMN IF NOT EXISTS employment_category TEXT NULL;

    -- HISTORY-COVERING backfill: every row (history rows included — the
    -- history unique index means closed predecessors exist) copies the
    -- employee's live users.employment_category. IS NULL predicate keeps a
    -- partial re-run from ever overwriting an already-valued row.
    UPDATE employee_profiles ep
       SET employment_category = u.employment_category
      FROM users u
     WHERE u.user_id = ep.employee_id
       AND ep.employment_category IS NULL;
END
$$;
-- S137-PROFILE-CATEGORY-SEGMENT-END

-- =========================================================================
-- S138 / TASK-13803 — hr_backdate_worklist (ADR-040 D8 / Increment 3 —
--   temporal editing): the HR DIAGNOSTIC WORKLIST for backdated corrections.
--
-- WHY: a backdated profile / agreement-code / employment-category change is
-- recorded truthfully in dated history (TASK-13801/13802), but the months it
-- reaches may ALREADY be exported to payroll (payroll_export_records) and the
-- holiday years it reaches may ALREADY be settled (vacation_settlements). No
-- recalculation happens automatically — ADR-013 forbids the cascade — so HR
-- needs a LIST of exactly which exported months / settled years a correction
-- has made stale. This table IS that list: a diagnostic worklist, never a
-- workflow engine. Resolution ('RECALCULATED' | 'DISMISSED') is HR's recorded
-- assertion; the derived "recalculated since / reversed since" flags are
-- computed at READ time from the CURRENT export hash / settlement sequence
-- against the baselines captured per trigger (never the operator's verb).
--
-- TWO row KINDS under one CHECK-tied shape (refinement rev 4 NEW-1):
--   • EXPORTED_MONTH — keys (year, month, export_id). export_id is a REFERENCE
--     to payroll_export_records.export_id and deliberately carries NO foreign
--     key: payroll_export_records is Payroll-context-OWNED (ADR-034; the
--     Backend reads it cross-context, never writes it), and a FK across that
--     ownership line would couple the two contexts' lifecycles — the same
--     no-FK precedent the *_audit tables follow (employee_profile_audit ~L598).
--   • SETTLED_YEAR — keys (entitlement_type, entitlement_year), the ADR-033
--     settlement tuple. SPECIAL_HOLIDAY's entitlement year is the taking-window
--     ACCRUAL year (S80/8001), not a calendar year.
--   The kind_keys CHECK forces each kind to populate exactly ITS key set.
--
-- triggers JSONB is an ARRAY of {kind, eventId, effectiveFrom, appendedAt,
-- actorId, baselineContentHash (EXPORTED_MONTH) | baselineSettlementSequence +
-- baselineSettlementState (SETTLED_YEAR)} — one element per correction that
-- touched the row. A later correction on an already-OPEN row APPENDS to the
-- array (and bumps version) instead of opening a second row: the two partial
-- UNIQUE indexes below enforce at most ONE OPEN row per key. Each element
-- captures its baseline AT ITS OWN APPEND TIME (Codex c2) — corrections advance
-- payroll_export_records.content_hash IN PLACE, so per-trigger "recalculated
-- since" = current hash <> that trigger's baseline is exact.
--
-- 3-path idempotent (the house guard pattern, in the S90 payroll_export_records
-- SHAPE — a brand-new table, so the CREATE ... IF NOT EXISTS statements ARE the
-- additive migration on every path and the DO block records only the ledger
-- key:
--   • greenfield first apply — table + indexes land, ledger row recorded;
--   • legacy first apply — same statements land the table on a pre-S138 DB;
--   • any re-apply — IF NOT EXISTS + ON CONFLICT DO NOTHING short-circuit.
--
-- The S138-BACKDATE-WORKLIST-SEGMENT markers are extracted VERBATIM by
-- BackdateWorklistMigrationTests (the S71/S72/S73/S136/S137 harness pattern:
-- the test replays this exact segment against a reconstructed pre-S138 schema,
-- twice) — keep the marker lines intact and keep all S138 DDL between them.
-- =========================================================================
-- S138-BACKDATE-WORKLIST-SEGMENT-BEGIN
CREATE TABLE IF NOT EXISTS hr_backdate_worklist (
    worklist_id         UUID         PRIMARY KEY,
    employee_id         TEXT         NOT NULL REFERENCES users(user_id),
    kind                TEXT         NOT NULL CHECK (kind IN ('EXPORTED_MONTH', 'SETTLED_YEAR')),
    -- EXPORTED_MONTH keys. export_id: REFERENCE only, NO FK (ADR-034 ownership line).
    year                INT          NULL,
    month               INT          NULL,
    export_id           UUID         NULL,
    -- SETTLED_YEAR keys (the ADR-033 settlement tuple minus sequence).
    entitlement_type    TEXT         NULL,
    entitlement_year    INT          NULL,
    -- The per-correction trigger array (see the header comment for the element shape).
    triggers            JSONB        NOT NULL,
    created_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    created_by          TEXT         NOT NULL,
    resolved_at         TIMESTAMPTZ  NULL,
    resolved_by         TEXT         NULL,
    resolution          TEXT         NULL,
    resolution_reason   TEXT         NULL,
    version             BIGINT       NOT NULL DEFAULT 1,
    CONSTRAINT hr_backdate_worklist_kind_keys CHECK (
        (kind = 'EXPORTED_MONTH'
            AND year IS NOT NULL AND month IS NOT NULL AND export_id IS NOT NULL
            AND entitlement_type IS NULL AND entitlement_year IS NULL)
        OR (kind = 'SETTLED_YEAR'
            AND entitlement_type IS NOT NULL AND entitlement_year IS NOT NULL
            AND year IS NULL AND month IS NULL AND export_id IS NULL)
    ),
    CONSTRAINT hr_backdate_worklist_month_range CHECK (month IS NULL OR month BETWEEN 1 AND 12),
    CONSTRAINT hr_backdate_worklist_triggers_array CHECK (
        jsonb_typeof(triggers) = 'array' AND jsonb_array_length(triggers) >= 1
    ),
    -- S144 (plain language): the worklist gains a third outcome, HANDLED_MANUALLY (HR fixed
    -- the month outside the system), so the allowed-outcome list is widened. It is now a
    -- NAMED table constraint (was an inline column CHECK) so it can be dropped and re-added
    -- on an existing database - the S122 idiom. The name is deliberately
    -- hr_backdate_worklist_resolution_check: Postgres auto-named the old inline CHECK exactly
    -- that, so the S144 segment's DROP CONSTRAINT IF EXISTS removes the old one instead of
    -- leaving two CHECKs (the old one would reject HANDLED_MANUALLY).
    CONSTRAINT hr_backdate_worklist_resolution_check CHECK (
        resolution IN ('RECALCULATED', 'DISMISSED', 'HANDLED_MANUALLY')
    ),
    -- The three resolution columns are all NULL (the row is open) or all NOT NULL (resolved).
    CONSTRAINT hr_backdate_worklist_resolution_paired CHECK (
        (resolved_at IS NULL AND resolved_by IS NULL AND resolution IS NULL)
        OR (resolved_at IS NOT NULL AND resolved_by IS NOT NULL AND resolution IS NOT NULL)
    )
);

-- At most ONE OPEN row per exported month / per settled year (a later trigger
-- APPENDS to the open row's triggers array; resolved rows free the key so a
-- later correction opens a fresh row with its own trigger history).
CREATE UNIQUE INDEX IF NOT EXISTS idx_hr_backdate_worklist_open_month
    ON hr_backdate_worklist (employee_id, year, month)
    WHERE resolved_at IS NULL AND kind = 'EXPORTED_MONTH';
CREATE UNIQUE INDEX IF NOT EXISTS idx_hr_backdate_worklist_open_year
    ON hr_backdate_worklist (employee_id, entitlement_type, entitlement_year)
    WHERE resolved_at IS NULL AND kind = 'SETTLED_YEAR';
-- The per-employee open-rows read (GET ?employeeId=...&open=true).
CREATE INDEX IF NOT EXISTS idx_hr_backdate_worklist_employee_open
    ON hr_backdate_worklist (employee_id)
    WHERE resolved_at IS NULL;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s138-backdate-worklist', 'S138/TASK-13803 (ADR-040 D8, Increment 3): hr_backdate_worklist — the HR diagnostic worklist for backdated profile / agreement-code / employment-category corrections. Two row kinds under one CHECK-tied shape: EXPORTED_MONTH (year, month, export_id — a REFERENCE to the Payroll-owned payroll_export_records, deliberately no FK per ADR-034) and SETTLED_YEAR (entitlement_type, entitlement_year — the ADR-033 tuple). triggers JSONB array appends one element per correction with the baseline export hash / settlement sequence+state captured at append time; two partial UNIQUE indexes enforce one OPEN row per key. A LIST, not a workflow: no automatic recalculation (ADR-013). Greenfield and legacy converge on the same file-scope CREATE IF NOT EXISTS statements; this block records only the ledger key.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;
-- S138-BACKDATE-WORKLIST-SEGMENT-END

-- =========================================================================
-- S144 (TASK-14400) - hr_backdate_worklist: the HANDLED_MANUALLY outcome and the
-- resolution pairing
--
-- WHY (plain language): the worklist has a third way to close a row -
-- HANDLED_MANUALLY, "HR fixed the month outside the system" (QUAL-165). The
-- database therefore must (1) accept that outcome, and (2) keep the three
-- resolution columns (resolved_at, resolved_by, resolution) all NULL while the row
-- is open and all NOT NULL once it is resolved.
--
-- The base CREATE inside the S138 segment above already carries the final shape,
-- so a greenfield database is correct from that CREATE alone. This segment
-- lands the same shape on a rerun/legacy database, where CREATE TABLE IF NOT
-- EXISTS is a no-op: the S122 guarded DROP-then-ADD idiom. The constraint name
-- hr_backdate_worklist_resolution_check is the name Postgres auto-gave the old
-- inline column CHECK, so the DROP removes it rather than leaving two CHECKs.
-- The pairing CHECK is dropped and re-added the same way, so a rerun database
-- ends with exactly the pairing the CREATE declares.
--
-- The segment is outside every other marker pair.
-- =========================================================================
-- S144-WORKLIST-HANDLED-MANUALLY-SEGMENT-BEGIN
ALTER TABLE hr_backdate_worklist
    DROP CONSTRAINT IF EXISTS hr_backdate_worklist_resolution_check;
ALTER TABLE hr_backdate_worklist
    ADD CONSTRAINT hr_backdate_worklist_resolution_check
    CHECK (resolution IN ('RECALCULATED', 'DISMISSED', 'HANDLED_MANUALLY'));

ALTER TABLE hr_backdate_worklist
    DROP CONSTRAINT IF EXISTS hr_backdate_worklist_resolution_paired;
ALTER TABLE hr_backdate_worklist
    ADD CONSTRAINT hr_backdate_worklist_resolution_paired
    CHECK (
        (resolved_at IS NULL AND resolved_by IS NULL AND resolution IS NULL)
        OR (resolved_at IS NOT NULL AND resolved_by IS NOT NULL AND resolution IS NOT NULL)
    );

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s144-worklist-handled-manually', 'S144/TASK-14400: hr_backdate_worklist gains the HANDLED_MANUALLY outcome (HR fixed the month outside the system). Named CHECK hr_backdate_worklist_resolution_check widened to three outcomes; hr_backdate_worklist_resolution_paired re-added: resolved_at, resolved_by and resolution are all NULL (open) or all NOT NULL (resolved).')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;
-- S144-WORKLIST-HANDLED-MANUALLY-SEGMENT-END

-- =========================================================================
-- S138 / TASK-13804 (ADR-040 D4 · Increment 3) — employee_profiles.
-- employment_category becomes NOT NULL: the S137 fail-safe is retired
--
-- WHY (plain language): S137 deliberately left the dated category column
-- NULLABLE. At that point only the four INSERT paths had been taught to fill
-- it, so the ruled posture was "a missed write must not crash a read": every
-- read did COALESCE(dated, live) and a NULL cell quietly degraded to the
-- employee's live users.employment_category, which in S137 was ALWAYS the
-- right answer (dated == live held by construction — users' category was
-- write-once). S138 makes the category an EDITABLE dated field: the temporal
-- writer stores it on every row it writes, in every router case, and a
-- BACKDATED change now creates a new dated row whose value legitimately
-- DIFFERS from the live column (which follows only the row covering TODAY).
-- The fail-safe therefore stops rescuing and starts LYING: substituting the
-- live value into a historical read would mislabel history. So the posture
-- flips to the house default — fail at INSERT (23502) where the bug is,
-- rather than absorbing it at read time. The two COALESCE reads
-- (EmployeeProfileRepository.ExecuteGetByEmployeeIdAsync,
-- EmploymentProfileResolver.GetByEmployeeIdAtAsync) are retired in the same
-- task; the dated cell is now the sole authority for a dated read.
--
-- WHAT IS GIVEN UP (the alternative considered): keeping the nullable column
-- would preserve "a forgotten write can never break a read". That resilience
-- is no longer worth its price — it can only be bought by answering a
-- historical question with today's value, and it hides the very defect it
-- absorbs. Cost of the flip: a future write path that forgets the column
-- fails its INSERT instead of degrading. That is the intended trade.
--
-- HISTORY IS NEVER REWRITTEN: this segment contains no UPDATE. The S137
-- segment above already valued every pre-existing row, and those rows are
-- write-once by Increment 3's precondition (a category CHANGE is a NEW dated
-- row, never an edit of a migrated one). A row still NULL at this point is a
-- row no known path can explain, so the census RAISES and NAMES the
-- profile_ids instead of guessing a value — the S136-EMPLOYMENT-WINDOW-CHECK
-- fail-loud precedent, deliberately unlike the S137 category segment, which
-- ran no census precisely because the COALESCE read absorbed a NULL.
-- The RAISE rolls back this DO block's own ledger INSERT, so after the
-- operator values the named rows a plain re-run executes the segment in full
-- (fix-then-rerun, never fix-then-unstick-the-ledger).
--
-- 3-path idempotent (the house guard pattern):
--   • greenfield first apply — the file-scope ADD COLUMN after the base
--     CREATE (~L590) already landed the column NOT NULL on the empty table;
--     the census sees zero rows and SET NOT NULL is a no-op on a column that
--     is already NOT NULL;
--   • legacy first apply — the column arrived NULLABLE in S137 and was
--     backfilled by the S137 segment above; the census proves zero NULLs
--     remain, then SET NOT NULL tightens it (or the RAISE halts the apply and
--     nothing changes);
--   • any re-apply — the schema_migrations ledger short-circuits.
--
-- Placed AFTER the S137-PROFILE-CATEGORY-SEGMENT and after the
-- S138-BACKDATE-WORKLIST-SEGMENT BY DESIGN: the census must run on the
-- POST-backfill population, or it would raise on rows S137 is about to fill.
--
-- The S138-PROFILE-CATEGORY-NOTNULL-SEGMENT markers are extracted VERBATIM by
-- ProfileCategoryNotNullMigrationTests (the S71/S72/S73/S136/S137 harness
-- pattern: the test replays this exact segment against a reconstructed
-- pre-S138 schema, twice, plus the NULL-row RAISE path) — keep the marker
-- lines intact and keep all S138 NOT-NULL DDL between them.
-- =========================================================================
-- S138-PROFILE-CATEGORY-NOTNULL-SEGMENT-BEGIN
DO $$
DECLARE
    null_count BIGINT;
    null_ids   TEXT;
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s138-profile-category-not-null', 'S138/TASK-13804 (ADR-040 D4, Increment 3): employee_profiles.employment_category ALTER COLUMN ... SET NOT NULL, reversing the S137 nullable-by-ruled-design posture. S137''s COALESCE(dated, live) fail-safe was correct while dated == live held by construction; S138 makes the category an editable dated field (the temporal writer stores it on every row, and a backdated change is a NEW dated row that may legitimately differ from the live users cache), so absorbing a missed write against users would MISLABEL history instead of rescuing it. Census FAILS LOUD with the offending profile_ids BEFORE tightening (the S136 employment-window precedent; NO auto-repair and NO UPDATE — the S137 backfill already valued every migrated row and those rows are write-once). The RAISE rolls back the ledger row, so fix-then-rerun re-executes the segment. Greenfield lands NOT NULL at the file-scope ADD COLUMN (~L590) on the empty table; the two COALESCE reads (EmployeeProfileRepository, EmploymentProfileResolver) are retired in the same task.')
    ON CONFLICT (migration_id) DO NOTHING;

    IF NOT FOUND THEN
        RETURN;
    END IF;

    -- Census BEFORE tightening (fail-loud — see the section comment): the
    -- predicate is the exact negation of the NOT NULL below.
    SELECT COUNT(*), string_agg(profile_id::text, ', ' ORDER BY profile_id::text)
      INTO null_count, null_ids
      FROM employee_profiles
     WHERE employment_category IS NULL;

    IF null_count > 0 THEN
        RAISE EXCEPTION 's138-profile-category-not-null: % employee_profiles row(s) still have employment_category IS NULL (profile_ids: %). The S137 backfill values every migrated row from users, and every production write path stores the category, so a NULL here is a row no known path explains — which category held over that row''s window is business history an operator must decide (ADR-040 D4). Value the named rows manually, then re-run; nothing was changed (this DO block, its ledger row included, rolls back with this exception).',
            null_count, null_ids;
    END IF;

    -- Idempotent by construction: SET NOT NULL is a no-op when the column is
    -- already NOT NULL (the greenfield path, where the file-scope ADD COLUMN
    -- landed it that way on the empty table).
    ALTER TABLE employee_profiles
    ALTER COLUMN employment_category SET NOT NULL;
END
$$;
-- S138-PROFILE-CATEGORY-NOTNULL-SEGMENT-END

-- =========================================================================
-- S146 / TASK-14601 - flex ledger on payroll_export_records.
-- In plain language: each paid month records the flex balance it opened and
-- closed at, and where the opening came from, on its export record, with the
-- month's flex outcome (the flex_* columns, documented at the CREATE). A raw
-- record has all of them NULL; a ledger record has the balances, a cap state
-- and the membership stretches set (the named CHECK). The unused
-- flex_balance_snapshots table is dropped. The base CREATE of
-- payroll_export_records already carries the columns and the CHECK; this
-- segment is the idempotent re-run form (ADD COLUMN IF NOT EXISTS, then the
-- CHECK dropped and re-added with identical text). Existing rows get all-NULL
-- balances, which the CHECK accepts.
--
-- Placed AFTER the S138-PROFILE-CATEGORY-NOTNULL-SEGMENT (the last segment)
-- and outside every other marker pair.
-- =========================================================================
-- S146-FLEX-LEDGER-SEGMENT-BEGIN
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS opening_balance NUMERIC NULL;
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS closing_balance NUMERIC NULL;
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS balance_provenance TEXT NULL;
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_cap_state TEXT NULL;
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_cap_removed_hours NUMERIC NULL CHECK (flex_cap_removed_hours >= 0);
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_exit_kind TEXT NULL;
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_exit_date DATE NULL;
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_exit_forfeited_hours NUMERIC NULL CHECK (flex_exit_forfeited_hours >= 0);
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_exit_deficit_hours NUMERIC NULL CHECK (flex_exit_deficit_hours >= 0);
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_minus_cap_breach_hours NUMERIC NULL CHECK (flex_minus_cap_breach_hours >= 0);
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_daily_cap_excess_hours NUMERIC NULL CHECK (flex_daily_cap_excess_hours >= 0);
ALTER TABLE payroll_export_records
    ADD COLUMN IF NOT EXISTS flex_membership_stretches TEXT NULL;

ALTER TABLE payroll_export_records
    DROP CONSTRAINT IF EXISTS payroll_export_records_balances_paired;
ALTER TABLE payroll_export_records
    ADD CONSTRAINT payroll_export_records_balances_paired
    CHECK (
        (opening_balance IS NULL AND closing_balance IS NULL AND balance_provenance IS NULL
            AND flex_cap_state IS NULL AND flex_cap_removed_hours IS NULL
            AND flex_exit_kind IS NULL AND flex_exit_date IS NULL
            AND flex_exit_forfeited_hours IS NULL AND flex_exit_deficit_hours IS NULL
            AND flex_minus_cap_breach_hours IS NULL AND flex_daily_cap_excess_hours IS NULL
            AND flex_membership_stretches IS NULL)
        OR (opening_balance IS NOT NULL AND closing_balance IS NOT NULL AND balance_provenance IS NOT NULL
            AND balance_provenance IN ('LEDGER_START', 'CHAINED', 'REHIRE')
            AND flex_cap_state IS NOT NULL AND flex_cap_state IN ('NO_CAP_CONFIGURED', 'WITHIN_CAP', 'FORFEITED', 'PAID_1_1', 'EXCEPTION', 'OFF_SCHEME')
            AND flex_cap_removed_hours IS NOT NULL AND flex_daily_cap_excess_hours IS NOT NULL
            AND (flex_cap_state NOT IN ('FORFEITED', 'PAID_1_1') OR flex_cap_removed_hours > 0)
            AND flex_membership_stretches IS NOT NULL
            AND flex_membership_stretches ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF)(; [0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF))*$'
            AND num_nonnulls(flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours) IN (0, 4)
            AND (flex_exit_kind IS NULL OR flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME'))
            AND (flex_exit_date IS NULL
                 OR flex_exit_date BETWEEN make_date(year, month, 1) AND ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))
            AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0)
            AND (flex_exit_kind IS DISTINCT FROM 'LEFT_SCHEME'
                 OR flex_exit_date <> ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)
                 OR closing_balance = 0)
            AND (flex_cap_state <> 'OFF_SCHEME'
                 OR (opening_balance = 0 AND closing_balance = 0
                     AND flex_cap_removed_hours = 0 AND flex_daily_cap_excess_hours = 0
                     AND flex_exit_kind IS NULL))
            AND (flex_minus_cap_breach_hours IS NULL
                 OR (flex_exit_kind IS DISTINCT FROM 'LEAVER'
                     AND flex_exit_date IS DISTINCT FROM ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))))
    );

DROP TABLE IF EXISTS flex_balance_snapshots;

DO $$
BEGIN
    INSERT INTO schema_migrations (migration_id, notes)
    VALUES ('s146-flex-ledger', 'S146/TASK-14601: payroll_export_records gains opening_balance, closing_balance (NUMERIC, no scale) and balance_provenance (LEDGER_START, CHAINED or REHIRE), all NULL or all set under the named CHECK payroll_export_records_balances_paired; the unused flex_balance_snapshots table is dropped. Pre-S146 databases are reseeded, not upgraded: existing rows keep all-NULL balances, which the CHECK accepts.')
    ON CONFLICT (migration_id) DO NOTHING;
END
$$;
-- S146-FLEX-LEDGER-SEGMENT-END

-- =========================================================================
-- One day, one answer (S157 / QUAL-325): the database refuses two rows that
-- cover the same day for the same key, and a row that ends before it starts.
--
--   {table}_end_not_before_start : effective_to >= effective_from. Equal dates
--     are allowed: such a row covers no days and is how a row is retired.
--   {table}_no_overlap : intervals are end-exclusive (ADR-018 D8), NULL = open.
--     A row that covers no days overlaps nothing.
--
-- customary_days keeps its stricter customary_days_valid_to_check and has two
-- overlap rules, because a row is either one date or a yearly month and day and
-- NULL never equals NULL in such a rule. '*' stands in for "all agreements", so
-- a row for all and a row for one agreement may cover the same day.
--
-- Placed LAST, so every unique index above is older than the overlap rule of
-- its table: PostgreSQL checks indexes in the order they were created, and a
-- clash of start days must keep answering 23505, not 23P01.
--
-- Idempotent: a rule is added only if pg_constraint lacks it.
-- A DATABASE MADE BEFORE THESE RULES MUST BE RESEEDED, not upgraded with this
-- file: it holds overlapping rows, and the file stops at the first one.
-- =========================================================================
-- S157-DATED-ROW-RULES-SEGMENT-BEGIN
CREATE EXTENSION IF NOT EXISTS btree_gist;

DO $$
DECLARE
    r RECORD;
BEGIN
    FOR r IN
        SELECT * FROM (VALUES
            ('employee_profiles',                'employee_id WITH =', ''),
            ('user_agreement_codes',             'user_id WITH =', ''),
            ('user_organisations',               'user_id WITH =', ''),
            ('local_agreement_profiles',         'org_id WITH =, agreement_code WITH =, ok_version WITH =', ''),
            ('wage_type_mappings',               'time_type WITH =, ok_version WITH =, agreement_code WITH =, position WITH =', ''),
            ('entitlement_configs',              'entitlement_type WITH =, agreement_code WITH =, ok_version WITH =', ''),
            ('role_config_overrides',            'employment_category WITH =, agreement_code WITH =, ok_version WITH =', ''),
            ('employee_entitlement_eligibility', 'employee_id WITH =, entitlement_type WITH =', ''),
            ('employee_hr_facts',                'employee_id WITH =', 'WHERE (status = ''ACTIVE'')'),
            ('reporting_lines',                  'employee_id WITH =, relationship WITH =', '')
        ) AS t(table_name, key_columns, condition)
    LOOP
        IF NOT EXISTS (SELECT 1 FROM pg_constraint
                       WHERE conrelid = r.table_name::regclass
                         AND conname = r.table_name || '_end_not_before_start') THEN
            EXECUTE format(
                'ALTER TABLE %I ADD CONSTRAINT %I CHECK (effective_to IS NULL OR effective_to >= effective_from)',
                r.table_name, r.table_name || '_end_not_before_start');
        END IF;

        IF NOT EXISTS (SELECT 1 FROM pg_constraint
                       WHERE conrelid = r.table_name::regclass
                         AND conname = r.table_name || '_no_overlap') THEN
            EXECUTE format(
                'ALTER TABLE %I ADD CONSTRAINT %I EXCLUDE USING gist (%s, daterange(effective_from, effective_to, ''[)'') WITH &&) %s',
                r.table_name, r.table_name || '_no_overlap', r.key_columns, r.condition);
        END IF;
    END LOOP;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint
                   WHERE conrelid = 'customary_days'::regclass
                     AND conname = 'customary_days_single_no_overlap') THEN
        ALTER TABLE customary_days ADD CONSTRAINT customary_days_single_no_overlap
            EXCLUDE USING gist (org_id WITH =, (COALESCE(agreement_code, '*')) WITH =, single_date WITH =,
                                daterange(valid_from, valid_to, '[)') WITH &&)
            WHERE (status = 'ACTIVE' AND single_date IS NOT NULL);
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_constraint
                   WHERE conrelid = 'customary_days'::regclass
                     AND conname = 'customary_days_recurring_no_overlap') THEN
        ALTER TABLE customary_days ADD CONSTRAINT customary_days_recurring_no_overlap
            EXCLUDE USING gist (org_id WITH =, (COALESCE(agreement_code, '*')) WITH =, recurring_month WITH =, recurring_day WITH =,
                                daterange(valid_from, valid_to, '[)') WITH &&)
            WHERE (status = 'ACTIVE' AND single_date IS NULL);
    END IF;
END
$$;
-- S157-DATED-ROW-RULES-SEGMENT-END
