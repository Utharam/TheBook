CREATE TABLE currencies (
  code TEXT PRIMARY KEY COLLATE NOCASE,
  name TEXT NOT NULL,
  decimal_places INTEGER NOT NULL DEFAULT 2 CHECK (decimal_places BETWEEN 0 AND 4),
  is_enabled INTEGER NOT NULL DEFAULT 1 CHECK (is_enabled IN (0,1)),
  is_default INTEGER NOT NULL DEFAULT 0 CHECK (is_default IN (0,1)),
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);

INSERT OR IGNORE INTO currencies (code, name, decimal_places, is_enabled, is_default, created_at, updated_at) VALUES
  ('INR', 'Indian Rupee', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('USD', 'US Dollar', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('EUR', 'Euro', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('GBP', 'British Pound Sterling', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('AED', 'UAE Dirham', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('SAR', 'Saudi Riyal', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('QAR', 'Qatari Riyal', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('KWD', 'Kuwaiti Dinar', 3, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('BHD', 'Bahraini Dinar', 3, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('OMR', 'Omani Rial', 3, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('JOD', 'Jordanian Dinar', 3, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now')),
  ('EGP', 'Egyptian Pound', 2, 1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), strftime('%Y-%m-%dT%H:%M:%fZ', 'now'));

-- Existing books: keep their base currency enabled even when it is not in the default set.
INSERT OR IGNORE INTO currencies (code, name, decimal_places, is_enabled, is_default, created_at, updated_at)
SELECT UPPER(base_currency),
       UPPER(base_currency),
       decimal_places,
       1,
       0,
       strftime('%Y-%m-%dT%H:%M:%fZ', 'now'),
       strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
FROM book;
UPDATE currencies
SET is_enabled = 1, updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
WHERE code COLLATE NOCASE = (SELECT base_currency FROM book LIMIT 1);

-- Existing foreign-currency lines: make sure every currency already used is available.
INSERT OR IGNORE INTO currencies (code, name, decimal_places, is_enabled, is_default, created_at, updated_at)
SELECT DISTINCT UPPER(currency_code),
       UPPER(currency_code),
       COALESCE(fx_scale, 2),
       1,
       0,
       strftime('%Y-%m-%dT%H:%M:%fZ', 'now'),
       strftime('%Y-%m-%dT%H:%M:%fZ', 'now')
FROM voucher_lines
WHERE currency_code IS NOT NULL AND LENGTH(TRIM(currency_code)) = 3;
