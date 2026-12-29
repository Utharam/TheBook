CREATE TABLE book_features (
  key TEXT PRIMARY KEY,
  value_json TEXT NOT NULL,
  updated_at TEXT NOT NULL
);

ALTER TABLE voucher_lines ADD COLUMN fx_amount_minor INTEGER; -- signed, same Dr/Cr sign as amount_minor
ALTER TABLE voucher_lines ADD COLUMN fx_scale INTEGER CHECK (fx_scale IS NULL OR fx_scale BETWEEN 0 AND 4);
