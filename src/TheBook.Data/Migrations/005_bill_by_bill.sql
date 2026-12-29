ALTER TABLE accounts ADD COLUMN is_bill_wise INTEGER NOT NULL DEFAULT 0 CHECK (is_bill_wise IN (0,1));

CREATE TABLE bills (
  id TEXT PRIMARY KEY,
  account_id TEXT NOT NULL REFERENCES accounts(id),
  bill_number TEXT NOT NULL,
  bill_date TEXT NOT NULL,
  due_date TEXT,
  original_amount_minor INTEGER NOT NULL CHECK (original_amount_minor <> 0),
  created_by_line_id TEXT REFERENCES voucher_lines(id),
  created_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_bills_account_number ON bills(account_id, bill_number COLLATE NOCASE);
CREATE INDEX ix_bills_account ON bills(account_id);
CREATE INDEX ix_bills_due_date ON bills(due_date);

CREATE TABLE bill_allocations (
  id TEXT PRIMARY KEY,
  voucher_line_id TEXT NOT NULL REFERENCES voucher_lines(id) ON DELETE CASCADE,
  bill_id TEXT REFERENCES bills(id),
  allocation_type TEXT NOT NULL CHECK (allocation_type IN ('NewRef','AgainstRef','OnAccount')),
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0),
  sort_order INTEGER NOT NULL DEFAULT 0,
  CHECK (
    (allocation_type = 'OnAccount' AND bill_id IS NULL)
    OR (allocation_type <> 'OnAccount' AND bill_id IS NOT NULL)
  )
);
CREATE INDEX ix_ba_line ON bill_allocations(voucher_line_id);
CREATE INDEX ix_ba_bill ON bill_allocations(bill_id);
