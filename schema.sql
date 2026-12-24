CREATE TABLE IF NOT EXISTS parking_vehicles (
        id INTEGER PRIMARY KEY,
        plate TEXT NOT NULL UNIQUE,
        owner TEXT NOT NULL,
        model TEXT NOT NULL,
        type TEXT NOT NULL DEFAULT 'automobile',
        properties TEXT,
        stored TEXT NOT NULL DEFAULT 'stored',
        nickname TEXT
);

CREATE INDEX IF NOT EXISTS parking_vehicles_owner_key ON parking_vehicles (owner);
CREATE INDEX IF NOT EXISTS parking_vehicles_stored_key ON parking_vehicles (stored);
