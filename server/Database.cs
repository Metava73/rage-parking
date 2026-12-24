namespace RageParking;

internal sealed record Vehicle(long Id, string Plate, string Owner, string Model, string Stored, string? Nickname)
{
        public Dictionary<string, object?> ToWire(bool owner = true)
        {
                Dictionary<string, object?> wire = new() { ["id"] = Id, ["plate"] = Plate, ["model"] = Model, ["stored"] = Stored, ["nickname"] = Nickname };
                if (owner)
                {
                        wire["owner"] = Owner;
                }
                return wire;
        }
}

internal sealed record VehicleProperties(float? EngineHealth, float? BodyHealth, float? PetrolTankHealth, float? DirtLevel, uint[]? Mods);

internal static class Database
{
        static async Task<bool> Changed(string sql, params object?[] parameters) => (await Dotnet.Server.Database.ExecuteAsync(sql, parameters)).Changes > 0;

        static Task<long> Count(string sql, params object?[] parameters) => Dotnet.Server.Database.ScalarAsync<long>(sql, parameters);

        public static async Task<(long Vehicles, long Reset)> Prepare()
        {
                string schema = Resources.LoadFile(Resource.Name, "schema.sql") ?? throw new InvalidOperationException("schema.sql could not be read");
                foreach (string statement in schema.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                        await Dotnet.Server.Database.ExecuteAsync(statement);
                }
                if (await Count("SELECT COUNT(*) FROM pragma_table_info('parking_vehicles') WHERE name = 'nickname'") == 0)
                {
                        await Dotnet.Server.Database.ExecuteAsync("ALTER TABLE parking_vehicles ADD COLUMN nickname TEXT");
                }
                long reset = (await Dotnet.Server.Database.ExecuteAsync("UPDATE parking_vehicles SET stored = 'stored' WHERE stored = 'outside'")).Changes;
                return (await Count("SELECT COUNT(*) FROM parking_vehicles"), reset);
        }

        public static Task<Vehicle?> GetVehicle(long id) => Dotnet.Server.Database.QuerySingleAsync<Vehicle>("SELECT id, plate, owner, model, stored, nickname FROM parking_vehicles WHERE id = ? LIMIT 1", id);

        public static Task<Vehicle?> GetVehicleByPlate(string plate) => Dotnet.Server.Database.QuerySingleAsync<Vehicle>("SELECT id, plate, owner, model, stored, nickname FROM parking_vehicles WHERE plate = ? LIMIT 1", plate);

        public static Task<IReadOnlyList<Vehicle>> GetOwnedVehicles(string owner) => Dotnet.Server.Database.QueryAsync<Vehicle>("SELECT id, plate, owner, model, stored, nickname FROM parking_vehicles WHERE owner = ? ORDER BY id ASC", owner);

        public static Task<long> CountOwned(string owner) => Count("SELECT COUNT(*) FROM parking_vehicles WHERE owner = ?", owner);

        public static async Task<bool> PlateTaken(string plate) => await Count("SELECT COUNT(*) FROM parking_vehicles WHERE plate = ?", plate) > 0;

        public static async Task<string?> GetProperties(long id) => await Dotnet.Server.Database.ScalarAsync("SELECT properties FROM parking_vehicles WHERE id = ?", id) as string;

        public static Task<bool> SetVehicleStatus(long id, string status, string? properties = null) => Changed("UPDATE parking_vehicles SET stored = ?, properties = COALESCE(?, properties) WHERE id = ?", status, properties, id);

        public static Task<bool> MoveVehicle(long id, string to, string from, string? properties = null) => Changed("UPDATE parking_vehicles SET stored = ?, properties = COALESCE(?, properties) WHERE id = ? AND stored = ?", to, properties, id, from);

        public static Task<bool> SetNickname(long id, string? nickname) => Changed("UPDATE parking_vehicles SET nickname = ? WHERE id = ?", nickname, id);

        public static Task<bool> SetOwner(long id, string owner) => Changed("UPDATE parking_vehicles SET owner = ? WHERE id = ?", owner, id);

        public static async Task<long> InsertVehicle(string plate, string owner, string model, string stored) => (await Dotnet.Server.Database.ExecuteAsync("INSERT INTO parking_vehicles (plate, owner, model, stored) VALUES (?, ?, ?, ?)", plate, owner, model, stored)).LastId;

        public static Task<bool> DeleteVehicle(string plate) => Changed("DELETE FROM parking_vehicles WHERE plate = ?", plate);
}
