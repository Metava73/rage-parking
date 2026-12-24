using System.Text.Json;
using System.Text.RegularExpressions;
using static RageParking.Utils;
using static RageParking.ParkingDatabase;

namespace RageParking;

internal readonly record struct Spawned(long Vehicle, int Player);

internal static class Garage
{
        const string PLATE_CHARS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        const float SPAWN_DISTANCE = 5.0f;

        public static readonly Dictionary<long, Spawned> SpawnedEntities = new();
        static readonly HashSet<long> busy = new();

        public static async Task<bool> IsGarageFull(string identity) => Config.Garage.MaxVehicles > 0 && await Count("SELECT COUNT(*) FROM parking_vehicles WHERE owner = ?", identity) >= Config.Garage.MaxVehicles;

        static long? SpawnAhead(int source, long ped, string model)
        {
                if (Engine.GetEntityCoords(ped) is not Vector3 coords || Engine.GetEntityHeading(ped) is not float heading)
                {
                        return null;
                }
                double rad = heading * Math.PI / 180.0;
                return Engine.CreateEntity("vehicle", model, new Vector3(coords.X + (float)Math.Sin(-rad) * SPAWN_DISTANCE, coords.Y + (float)Math.Cos(-rad) * SPAWN_DISTANCE, coords.Z), new Engine.CreateEntityOptions(heading, source));
        }

        static void SendList(int source, IReadOnlyList<Vehicle> vehicles, string? title, bool readOnly)
        {
                Engine.EmitClient(source, "Parking::Client::List", vehicles.Select(vehicle => (object?)new Dictionary<string, object?> { ["id"] = vehicle.Id, ["plate"] = vehicle.Plate, ["model"] = vehicle.Model, ["stored"] = vehicle.Stored, ["nickname"] = vehicle.Nickname }).ToArray(), title, readOnly);
        }

        public static long? FindSpawnedEntity(long vehicleId)
        {
                foreach (var (entity, spawned) in SpawnedEntities)
                {
                        if (spawned.Vehicle == vehicleId)
                        {
                                return entity;
                        }
                }
                return null;
        }

        public static void RemoveSpawned(long vehicleId)
        {
                if (FindSpawnedEntity(vehicleId) is not long entity)
                {
                        return;
                }
                SpawnedEntities.Remove(entity);
                Engine.DeleteEntity(entity);
        }

        public static async Task<string?> GenerateUniquePlate()
        {
                for (int i = 0; i < 20; i++)
                {
                        string plate = new(Enumerable.Range(0, 8).Select(_ => PLATE_CHARS[Random.Shared.Next(PLATE_CHARS.Length)]).ToArray());
                        if (await Count("SELECT COUNT(*) FROM parking_vehicles WHERE plate = ?", plate) == 0)
                        {
                                return plate;
                        }
                }
                return null;
        }

        public static async Task ListVehicles(int source)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                IReadOnlyList<Vehicle> vehicles = await GetOwnedVehicles(identity);
                if (vehicles.Count == 0)
                {
                        Notify(source, "You do not own any vehicles!");
                        return;
                }

                SendList(source, vehicles, null, false);
        }

        public static async Task ParkVehicle(int source)
        {
                if (IsThrottled(source) || Identity(source) is not string identity || Ped(source) is not long ped)
                {
                        return;
                }

                if (Engine.GetVehiclePedIsIn(ped) is not long entity)
                {
                        Notify(source, "You are not inside of a vehicle!");
                        return;
                }

                if (Engine.GetPedInVehicleSeat(entity, 0) != ped)
                {
                        Notify(source, "You must be the driver to park!");
                        return;
                }

                Vehicle? vehicle = SpawnedEntities.TryGetValue(entity, out Spawned spawned) ? await GetVehicle(spawned.Vehicle) : null;
                if (vehicle == null)
                {
                        Notify(source, "This vehicle is not registered in the system");
                        return;
                }

                if (vehicle.Owner != identity)
                {
                        Notify(source, "You are not the owner of this vehicle!");
                        return;
                }

                if (vehicle.Stored != OUTSIDE)
                {
                        Notify(source, "This vehicle cannot be parked");
                        return;
                }

                if (busy.Contains(vehicle.Id))
                {
                        Notify(source, "Please wait before performing another vehicle action");
                        return;
                }

                if (!CheckCooldown(source))
                {
                        return;
                }

                busy.Add(vehicle.Id);
                try
                {
                        Engine.EntitySyncState? state = Engine.GetEntitySyncState(entity);
                        IReadOnlyList<uint>? mods = Engine.GetVehicleModItems(entity);
                        string? properties = state?.EngineHealth == null && mods == null ? null : JsonSerializer.Serialize(new VehicleProperties(state?.EngineHealth, state?.BodyHealth, state?.PetrolTankHealth, state?.DirtLevel, mods?.ToArray()), Json);

                        if (!SpawnedEntities.TryGetValue(entity, out Spawned still) || still.Vehicle != vehicle.Id || !Engine.EntityExists(entity))
                        {
                                Notify(source, "This vehicle cannot be parked");
                                return;
                        }

                        // Add your inventory check here before deducting (Config.Garage.StoreCost is the amount).
                        // Add your money deduction here.

                        if (!await Changed("UPDATE parking_vehicles SET stored = 'stored', properties = COALESCE(?, properties) WHERE id = ? AND stored = 'outside'", properties, vehicle.Id))
                        {
                                Notify(source, "This vehicle cannot be parked");
                                return;
                        }

                        SpawnedEntities.Remove(entity);
                        Engine.DeleteEntity(entity);
                }
                finally
                {
                        busy.Remove(vehicle.Id);
                }

                Notify(source, "Successfully parked vehicle");
                _ = SendLog($"[VEHICLE] {DisplayName(source)} ({source}) parked vehicle #{vehicle.Id} ({vehicle.Model}) [{vehicle.Plate}] at {FormatCoords(ped)}.");
        }

        public static async Task SpawnVehicle(int source, long vehicleId)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                if (vehicleId <= 0)
                {
                        Notify(source, "Invalid vehicle ID");
                        return;
                }

                Vehicle? vehicle = await GetVehicle(vehicleId);
                if (vehicle == null || vehicle.Owner != identity)
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                if (vehicle.Stored != STORED)
                {
                        Notify(source, "Vehicle is not in storage!");
                        return;
                }

                if (Ped(source) is not long ped)
                {
                        return;
                }

                if (busy.Contains(vehicleId))
                {
                        Notify(source, "Please wait before performing another vehicle action");
                        return;
                }

                if (!CheckCooldown(source))
                {
                        return;
                }

                // Add your inventory check here before deducting (Config.Garage.RetrieveCost is the amount).
                // Add your money deduction here.

                busy.Add(vehicleId);
                bool reserved;
                try
                {
                        reserved = await SetVehicleStatusAtomic(vehicleId, OUTSIDE, STORED);
                }
                finally
                {
                        busy.Remove(vehicleId);
                }
                if (!reserved)
                {
                        Notify(source, "Vehicle is not in storage!");
                        return;
                }

                if (SpawnAhead(source, ped, vehicle.Model) is not long entity)
                {
                        await SetVehicleStatusAtomic(vehicleId, STORED, OUTSIDE);
                        Notify(source, "Failed to spawn the vehicle");
                        return;
                }

                SpawnedEntities[entity] = new Spawned(vehicleId, source);
                Engine.SetVehicleNumberPlateText(entity, vehicle.Plate);

                try
                {
                        if (await Database.ScalarAsync("SELECT properties FROM parking_vehicles WHERE id = ?", vehicleId) is string saved && JsonSerializer.Deserialize<VehicleProperties>(saved, Json) is VehicleProperties properties)
                        {
                                if (properties.EngineHealth is float engine)
                                {
                                        Engine.SetVehicleEngineHealth(entity, engine);
                                }
                                if (properties.BodyHealth is float body)
                                {
                                        Engine.SetVehicleBodyHealth(entity, Math.Clamp(body, 0.0f, 10000.0f));
                                }
                                if (properties.PetrolTankHealth is float petrol)
                                {
                                        Engine.SetVehiclePetrolTankHealth(entity, petrol);
                                }
                                if (properties.DirtLevel is float dirt)
                                {
                                        Engine.SetVehicleDirtLevel(entity, dirt);
                                }
                                if (properties.Mods is uint[] mods)
                                {
                                        Engine.SetVehicleModItems(entity, mods);
                                }
                        }
                }
                catch (Exception exception)
                {
                        Log.Warn($"failed to restore vehicle properties for #{vehicleId}: {exception.Message}");
                }

                Notify(source, "Successfully spawned vehicle");
                _ = SendLog($"[VEHICLE] {DisplayName(source)} ({source}) spawned vehicle #{vehicleId} ({vehicle.Model}) [{vehicle.Plate}] at {FormatCoords(ped)}.");
        }

        public static async Task RenameVehicle(int source, long vehicleId, string nickname)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                string name = nickname.Trim();
                if (name.Length > 24 || name.Any(char.IsControl))
                {
                        Notify(source, "A nickname is up to 24 characters");
                        return;
                }

                Vehicle? vehicle = await GetVehicle(vehicleId);
                if (vehicle == null || vehicle.Owner != identity)
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                if (!await Changed("UPDATE parking_vehicles SET nickname = ? WHERE id = ?", name.Length > 0 ? name : null, vehicleId))
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                Notify(source, name.Length > 0 ? $"Renamed {vehicle.Plate} to {name}" : $"Cleared the nickname of {vehicle.Plate}");
                SendList(source, await GetOwnedVehicles(identity), null, false);
        }

        public static async Task ReturnVehicle(int source, long vehicleId)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                if (vehicleId <= 0)
                {
                        Notify(source, "Invalid vehicle ID");
                        return;
                }

                if (Ped(source) is not long ped)
                {
                        return;
                }

                ImpoundLocation area = Config.Impound.Location;
                if (Engine.GetEntityCoords(ped) is not Vector3 coords || Vector3.DistanceSquared(coords, new Vector3(area.X, area.Y, area.Z)) > area.Radius * area.Radius)
                {
                        Notify(source, "You are not in the impound area!");
                        return;
                }

                Vehicle? vehicle = await GetVehicle(vehicleId);
                if (vehicle == null || vehicle.Owner != identity)
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                if (!CheckCooldown(source))
                {
                        return;
                }

                // Add your inventory check here before deducting (Config.Impound.Cost is the amount).
                // Add your money deduction here.

                if (!await SetVehicleStatusAtomic(vehicleId, STORED, IMPOUND))
                {
                        Notify(source, "Vehicle is not impounded!");
                        return;
                }

                Notify(source, "Successfully returned vehicle from impound");
                _ = SendLog($"[VEHICLE] {DisplayName(source)} ({source}) returned vehicle #{vehicleId} from impound.");
        }

        public static async Task AdminGiveVehicle(int? source, string model, int playerId, string type)
        {
                if (!IsAdmin(source))
                {
                        return;
                }

                if (!IsValidModelName(model))
                {
                        Notify(source, "Invalid vehicle model name");
                        return;
                }

                if (!IsValidVehicleType(type))
                {
                        Notify(source, $"Invalid vehicle type, use one of: {string.Join(", ", VehicleTypes)}");
                        return;
                }

                if (Identity(playerId) is not string targetIdentity)
                {
                        Notify(source, "No player with the specified ID found");
                        return;
                }

                if (!await KnownModel(source, source ?? playerId, model))
                {
                        return;
                }

                if (await IsGarageFull(targetIdentity))
                {
                        Notify(source, "This player has reached the maximum number of vehicles");
                        return;
                }

                if (await GenerateUniquePlate() is not string plate)
                {
                        Notify(source, "Failed to generate a unique plate");
                        return;
                }

                if (await InsertVehicle(plate, targetIdentity, model, type) == 0)
                {
                        Notify(source, "Failed to give vehicle");
                        return;
                }

                Notify(source, "Successfully gave vehicle");
        }

        public static async Task AdminDeleteVehicle(int? source, string plate)
        {
                if (!IsAdmin(source))
                {
                        return;
                }

                if (!Regex.IsMatch(plate, "^[A-Z0-9]{1,8}$"))
                {
                        Notify(source, "Invalid plate number");
                        return;
                }

                if (await GetVehicleByPlate(plate) is not Vehicle existing)
                {
                        Notify(source, "Failed to find vehicle");
                        return;
                }

                if (!await DeleteVehicle(plate))
                {
                        Notify(source, "Failed to delete vehicle with the specified plate number from the database");
                        return;
                }

                RemoveSpawned(existing.Id);

                Notify(source, "Successfully deleted vehicle with the specified plate number from the database");
        }

        public static async Task AdminSetVehicle(int source, string model, string type)
        {
                if (!IsAdmin(source) || Ped(source) is not long ped || Identity(source) is not string identity)
                {
                        return;
                }

                if (!IsValidModelName(model))
                {
                        Notify(source, "Invalid vehicle model name");
                        return;
                }

                if (!IsValidVehicleType(type))
                {
                        Notify(source, $"Invalid vehicle type, use one of: {string.Join(", ", VehicleTypes)}");
                        return;
                }

                if (!await KnownModel(source, source, model))
                {
                        return;
                }

                if (await IsGarageFull(identity))
                {
                        Notify(source, "You have reached the maximum number of vehicles");
                        return;
                }

                if (await GenerateUniquePlate() is not string plate)
                {
                        Notify(source, "Failed to generate a unique plate");
                        return;
                }

                if (SpawnAhead(source, ped, model) is not long entity)
                {
                        Notify(source, "Failed to spawn the vehicle");
                        return;
                }

                long vehicleId = 0;
                try
                {
                        vehicleId = await InsertVehicle(plate, identity, model, type, OUTSIDE);
                }
                finally
                {
                        if (vehicleId == 0)
                        {
                                Engine.DeleteEntity(entity);
                        }
                }
                if (vehicleId == 0)
                {
                        Notify(source, "Failed to spawn the vehicle");
                        return;
                }

                SpawnedEntities[entity] = new Spawned(vehicleId, source);
                Engine.SetVehicleNumberPlateText(entity, plate);

                Notify(source, "Successfully spawned vehicle");
        }

        public static async Task AdminViewVehicles(int source, int playerId)
        {
                if (!IsAdmin(source))
                {
                        return;
                }

                if (Identity(playerId) is not string targetIdentity)
                {
                        Notify(source, "No player with the specified ID found");
                        return;
                }

                IReadOnlyList<Vehicle> vehicles = await GetOwnedVehicles(targetIdentity);
                if (vehicles.Count == 0)
                {
                        Notify(source, "No vehicles found for player with the specified ID");
                        return;
                }

                string targetName = DisplayName(playerId);
                SendList(source, vehicles, $"{targetName}'s Vehicles", true);
                _ = SendLog($"{DisplayName(source)} ({source}) viewed vehicles for {targetName} ({playerId}).");
        }
}
