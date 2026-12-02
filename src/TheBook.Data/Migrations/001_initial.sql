CREATE TABLE book (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  legal_name TEXT,
  base_currency TEXT NOT NULL,
  decimal_places INTEGER NOT NULL CHECK (decimal_places BETWEEN 0 AND 4),
  fiscal_year_start_month INTEGER NOT NULL CHECK (fiscal_year_start_month BETWEEN 1 AND 12),
  books_start_date TEXT NOT NULL,
  created_at TEXT NOT NULL
);

CREATE TABLE accounts (
  id TEXT PRIMARY KEY,
  parent_id TEXT REFERENCES accounts(id) ON DELETE SET NULL,
  code TEXT NOT NULL,
  name TEXT NOT NULL,
  type TEXT NOT NULL CHECK (type IN ('Asset','Liability','Equity','Revenue','Expense')),
  is_group INTEGER NOT NULL CHECK (is_group IN (0,1)),
  is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
  description TEXT,
  sort_order INTEGER NOT NULL DEFAULT 0,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_accounts_code ON accounts(code);
CREATE INDEX ix_accounts_parent ON accounts(parent_id);

CREATE TABLE vouchers (
  id TEXT PRIMARY KEY,
  type TEXT NOT NULL CHECK (type IN ('Opening','Journal','Receipt','Payment','Contra','Sales','Purchase')),
  number TEXT NOT NULL,
  date TEXT NOT NULL,
  narration TEXT,
  reference TEXT,
  flow_run_id TEXT,
  reversal_of_id TEXT REFERENCES vouchers(id),
  is_reversal INTEGER NOT NULL DEFAULT 0 CHECK (is_reversal IN (0,1)),
  is_reversed INTEGER NOT NULL DEFAULT 0 CHECK (is_reversed IN (0,1)),
  created_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_vouchers_number ON vouchers(number);
CREATE UNIQUE INDEX ux_vouchers_reversal ON vouchers(reversal_of_id)
  WHERE reversal_of_id IS NOT NULL;
CREATE UNIQUE INDEX ux_vouchers_opening ON vouchers(type)
  WHERE type = 'Opening' AND is_reversed = 0 AND is_reversal = 0;
CREATE INDEX ix_vouchers_date ON vouchers(date);
CREATE INDEX ix_vouchers_flow_run ON vouchers(flow_run_id);

CREATE TABLE voucher_lines (
  id TEXT PRIMARY KEY,
  voucher_id TEXT NOT NULL REFERENCES vouchers(id) ON DELETE CASCADE,
  account_id TEXT NOT NULL REFERENCES accounts(id),
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0),
  memo TEXT,
  sort_order INTEGER NOT NULL,
  currency_code TEXT,
  fx_rate TEXT
);
CREATE INDEX ix_voucher_lines_voucher ON voucher_lines(voucher_id);
CREATE INDEX ix_voucher_lines_account ON voucher_lines(account_id);

CREATE TABLE flow_templates (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  category TEXT NOT NULL,
  description TEXT,
  definition_json TEXT NOT NULL,
  is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);

CREATE TABLE flow_runs (
  id TEXT PRIMARY KEY,
  template_id TEXT NOT NULL REFERENCES flow_templates(id),
  template_snapshot_json TEXT NOT NULL,
  inputs_json TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE INDEX ix_flow_runs_template ON flow_runs(template_id);

CREATE TABLE number_sequences (
  prefix TEXT NOT NULL,
  fiscal_year INTEGER NOT NULL,
  next_value INTEGER NOT NULL,
  PRIMARY KEY (prefix, fiscal_year)
);

CREATE TABLE schema_migrations (
  version INTEGER PRIMARY KEY,
  applied_at TEXT NOT NULL
);
