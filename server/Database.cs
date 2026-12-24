namespace RageParking;

internal sealed record Vehicle(long Id, string Plate, string Owner, string Model, string Type, string Stored, string? Nickname)
{
        public Dictionary<string, object?> ToWire() => new() { ["id"] = Id, ["plate"] = Plate, ["owner"] = Owner, ["model"] = Model, ["type"] = Type, ["stored"] = Stored, ["nickname"] = Nickname };
}

internal sealed record VehicleProperties(float? EngineHealth, float? BodyHealth, float? PetrolTankHealth, float? DirtLevel, uint[]? Mods);

internal static class ParkingDatabase
{
        public const string STORED = "stored";
        public const string OUTSIDE = "outside";
        public const string IMPOUND = "impound";

        const string COLUMNS = "id, plate, owner, model, type, stored, nickname";

        public static async Task<bool> Changed(string sql, params object?[] parameters) => (await Database.ExecuteAsync(sql, parameters)).Changes > 0;

        public static Task<long> Count(string sql, params object?[] parameters) => Database.ScalarAsync<long>(sql, parameters);

        public static Task<Vehicle?> GetVehicle(long id) => Database.QuerySingleAsync<Vehicle>($"SELECT {COLUMNS} FROM parking_vehicles WHERE id = ? LIMIT 1", id);

        public static Task<Vehicle?> GetVehicleByPlate(string plate) => Database.QuerySingleAsync<Vehicle>($"SELECT {COLUMNS} FROM parking_vehicles WHERE plate = ? LIMIT 1", plate);

        public static Task<IReadOnlyList<Vehicle>> GetOwnedVehicles(string owner) => Database.QueryAsync<Vehicle>($"SELECT {COLUMNS} FROM parking_vehicles WHERE owner = ? ORDER BY id ASC", owner);

        public static Task<bool> SetVehicleStatus(long id, string status) => Changed("UPDATE parking_vehicles SET stored = ? WHERE id = ?", status, id);

        public static Task<bool> SetVehicleStatusAtomic(long id, string newStatus, string expectedStatus) => Changed("UPDATE parking_vehicles SET stored = ? WHERE id = ? AND stored = ?", newStatus, id, expectedStatus);

        public static async Task<long> InsertVehicle(string plate, string owner, string model, string type = "automobile", string stored = STORED) => (await Database.ExecuteAsync("INSERT INTO parking_vehicles (plate, owner, model, type, stored) VALUES (?, ?, ?, ?, ?)", plate, owner, model, type, stored)).LastId;

        public static Task<bool> DeleteVehicle(string plate) => Changed("DELETE FROM parking_vehicles WHERE plate = ?", plate);
}
