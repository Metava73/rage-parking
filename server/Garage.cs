using System.Text.Json;
using System.Text.RegularExpressions;
using static RageParking.Utils;
using static RageParking.Database;

namespace RageParking;

internal readonly record struct Spawned(long Vehicle, int Player);

internal static class Garage
{
        const int NicknameMost = 24;
        const long LostCheckMs = 2000;

        public static readonly Dictionary<long, Spawned> SpawnedEntities = new();
        static readonly HashSet<long> busy = new();

        public static async Task<bool> IsGarageFull(string identity) => Config.Garage.MaxVehicles > 0 && await CountOwned(identity) >= Config.Garage.MaxVehicles;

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

        public static async Task ReleaseAll(int player)
        {
                foreach (var (entity, spawned) in SpawnedEntities.Where(pair => pair.Value.Player == player).ToList())
                {
                        string? properties = Snapshot(entity);
                        SpawnedEntities.Remove(entity);
                        Engine.DeleteEntity(entity);
                        await MoveVehicle(spawned.Vehicle, StatusStored, StatusOutside, properties);
                }
        }

        public static void WatchLost()
        {
                Timers.Every(LostCheckMs, async () =>
                {
                        foreach (var (entity, spawned) in SpawnedEntities.Where(pair => !Engine.EntityExists(pair.Key)).ToList())
                        {
                                SpawnedEntities.Remove(entity);
                                if (!await MoveVehicle(spawned.Vehicle, StatusImpound, StatusOutside) || await GetVehicle(spawned.Vehicle) is not Vehicle vehicle)
                                {
                                        continue;
                                }
                                if (GetPlayer(vehicle.Owner) is int owner)
                                {
                                        Notify(owner, $"Your {vehicle.Nickname ?? vehicle.Model} [{vehicle.Plate}] was lost and is at the impound");
                                }
                                _ = SendLog($"[VEHICLE] Vehicle #{vehicle.Id} ({vehicle.Model}) [{vehicle.Plate}] was lost and sent to the impound.");
                        }
                });
        }

        public static async Task<string?> PrepareVehicle(int? source, string identity, string model, string type, int? asked)
        {
                if (!IsValidModelName(model))
                {
                        Notify(source, "Invalid vehicle model name");
                        return null;
                }

                if (!IsValidVehicleType(type))
                {
                        Notify(source, $"Invalid vehicle type, use one of: {string.Join(", ", VehicleTypes)}");
                        return null;
                }

                if (asked is int player && !await KnownModel(source, player, model))
                {
                        return null;
                }

                if (await IsGarageFull(identity))
                {
                        Notify(source, Identity(source) == identity ? "You have reached the maximum number of vehicles" : "This player has reached the maximum number of vehicles");
                        return null;
                }

                if (await GenerateUniquePlate() is not string plate)
                {
                        Notify(source, "Failed to generate a unique plate");
                        return null;
                }

                return plate;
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
                        Notify(source, "You do not own any vehicles");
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
                        Notify(source, "You are not inside of a vehicle");
                        return;
                }

                if (Engine.GetPedInVehicleSeat(entity, 0) != ped)
                {
                        Notify(source, "You must be the driver to park");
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
                        Notify(source, "You are not the owner of this vehicle");
                        return;
                }

                if (vehicle.Stored != StatusOutside)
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
                        string? properties = Snapshot(entity);

                        if (!SpawnedEntities.TryGetValue(entity, out Spawned still) || still.Vehicle != vehicle.Id || !Engine.EntityExists(entity))
                        {
                                Notify(source, "This vehicle cannot be parked");
                                return;
                        }

                        if (!await MoveVehicle(vehicle.Id, StatusStored, StatusOutside, properties))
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

                if (vehicle.Stored != StatusStored)
                {
                        Notify(source, "Vehicle is not in storage");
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

                busy.Add(vehicleId);
                bool reserved;
                try
                {
                        reserved = await MoveVehicle(vehicleId, StatusOutside, StatusStored);
                }
                finally
                {
                        busy.Remove(vehicleId);
                }
                if (!reserved)
                {
                        Notify(source, "Vehicle is not in storage");
                        return;
                }

                if (SpawnAhead(source, ped, vehicle.Model) is not long entity)
                {
                        await MoveVehicle(vehicleId, StatusStored, StatusOutside);
                        Notify(source, "Failed to spawn the vehicle");
                        return;
                }

                SpawnedEntities[entity] = new Spawned(vehicleId, source);
                Engine.SetVehicleNumberPlateText(entity, vehicle.Plate);

                try
                {
                        if (await GetProperties(vehicleId) is string saved && JsonSerializer.Deserialize<VehicleProperties>(saved, Json) is VehicleProperties properties)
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
                        Log.Warn($"Failed to restore vehicle properties for #{vehicleId}: {exception.Message}");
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
                if (name.Length > NicknameMost || name.Any(c => char.IsControl(c) || c == '~'))
                {
                        Notify(source, $"A nickname is up to {NicknameMost} characters, without ~");
                        return;
                }

                Vehicle? vehicle = await GetVehicle(vehicleId);
                if (vehicle == null || vehicle.Owner != identity)
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                if (!await SetNickname(vehicleId, name.Length > 0 ? name : null))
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
                        Notify(source, "You are not in the impound area");
                        return;
                }

                Vehicle? vehicle = await GetVehicle(vehicleId);
                if (vehicle == null || vehicle.Owner != identity)
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                if (vehicle.Stored != StatusImpound)
                {
                        Notify(source, "Vehicle is not impounded");
                        return;
                }

                if (!CheckCooldown(source))
                {
                        return;
                }

                if (!await MoveVehicle(vehicleId, StatusStored, StatusImpound))
                {
                        Notify(source, "Vehicle is not impounded");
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

                if (Identity(playerId) is not string targetIdentity)
                {
                        Notify(source, "No player with the specified ID found");
                        return;
                }

                if (await PrepareVehicle(source, targetIdentity, model, type, source ?? playerId) is not string plate)
                {
                        return;
                }

                if (await InsertVehicle(plate, targetIdentity, model, type, StatusStored) == 0)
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

                if (!Regex.IsMatch(plate, $"^[A-Z0-9]{{1,{PlateLength}}}$"))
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

                if (await PrepareVehicle(source, identity, model, type, source) is not string plate)
                {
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
                        vehicleId = await InsertVehicle(plate, identity, model, type, StatusOutside);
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
