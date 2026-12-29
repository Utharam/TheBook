CREATE TABLE audit_notes (
  id TEXT PRIMARY KEY,
  number TEXT NOT NULL UNIQUE,
  date TEXT NOT NULL,
  account_id TEXT REFERENCES accounts(id),
  voucher_id TEXT REFERENCES vouchers(id),
  flow_run_id TEXT,
  reason TEXT NOT NULL,
  narrative TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE INDEX ix_audit_notes_account ON audit_notes(account_id);
CREATE INDEX ix_audit_notes_voucher ON audit_notes(voucher_id);
CREATE INDEX ix_audit_notes_date ON audit_notes(date);

CREATE TABLE audit_events (
  id TEXT PRIMARY KEY,
  occurred_at TEXT NOT NULL,
  event_type TEXT NOT NULL,
  entity_type TEXT NOT NULL,
  entity_id TEXT,
  summary TEXT NOT NULL,
  details_json TEXT
);
CREATE INDEX ix_audit_events_occurred_at ON audit_events(occurred_at);
CREATE INDEX ix_audit_events_entity ON audit_events(entity_type, entity_id);

-- Notes and events are append-only records: corrections are new rows, never edits.
CREATE TRIGGER trg_audit_notes_no_update
BEFORE UPDATE ON audit_notes
BEGIN
  SELECT RAISE(ABORT, 'audit_notes is append-only');
END;

CREATE TRIGGER trg_audit_notes_no_delete
BEFORE DELETE ON audit_notes
BEGIN
  SELECT RAISE(ABORT, 'audit_notes is append-only');
END;

CREATE TRIGGER trg_audit_events_no_update
BEFORE UPDATE ON audit_events
BEGIN
  SELECT RAISE(ABORT, 'audit_events is append-only');
END;

CREATE TRIGGER trg_audit_events_no_delete
BEFORE DELETE ON audit_events
BEGIN
  SELECT RAISE(ABORT, 'audit_events is append-only');
END;
