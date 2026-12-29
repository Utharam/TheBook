CREATE TABLE cost_categories (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
  sort_order INTEGER NOT NULL DEFAULT 0,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_cost_categories_name ON cost_categories(name COLLATE NOCASE);

CREATE TABLE cost_centres (
  id TEXT PRIMARY KEY,
  category_id TEXT NOT NULL REFERENCES cost_categories(id),
  parent_id TEXT REFERENCES cost_centres(id) ON DELETE SET NULL,
  code TEXT,
  name TEXT NOT NULL,
  is_group INTEGER NOT NULL DEFAULT 0 CHECK (is_group IN (0,1)),
  is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
  description TEXT,
  sort_order INTEGER NOT NULL DEFAULT 0,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_cost_centres_cat_name ON cost_centres(category_id, name COLLATE NOCASE);
CREATE INDEX ix_cost_centres_parent ON cost_centres(parent_id);

CREATE TABLE voucher_line_cost_allocations (
  id TEXT PRIMARY KEY,
  voucher_line_id TEXT NOT NULL REFERENCES voucher_lines(id) ON DELETE CASCADE,
  cost_centre_id TEXT NOT NULL REFERENCES cost_centres(id),
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0),
  sort_order INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX ix_vlca_line ON voucher_line_cost_allocations(voucher_line_id);
CREATE INDEX ix_vlca_centre ON voucher_line_cost_allocations(cost_centre_id);
