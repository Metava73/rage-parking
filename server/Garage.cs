using System.Text.Json;
using System.Text.RegularExpressions;
using static RageParking.Utils;
using static RageParking.Database;

namespace RageParking;

internal readonly record struct Spawned(long Vehicle, int Player);

internal static class Garage
{
        public static readonly Dictionary<long, Spawned> SpawnedEntities = new();

        public static async Task<bool> IsGarageFull(string identity) => Config.Garage.MaxVehicles > 0 && await CountOwned(identity) >= Config.Garage.MaxVehicles;

        static void SendList(int source, IReadOnlyList<Vehicle> vehicles, string? title, bool readOnly, string tab = "garage")
        {
                Engine.EmitClient(source, "Parking::Client::List", vehicles.Select(vehicle => (object?)vehicle.ToWire(false)).ToArray(), title, readOnly, tab);
        }

        static bool AtImpound(int source, long ped)
        {
                ImpoundLocation area = Config.Impound.Location;
                if (Engine.GetEntityCoords(ped) is Vector3 coords && Vector3.DistanceSquared(coords, new Vector3(area.X, area.Y, area.Z)) <= area.Radius * area.Radius)
                {
                        return true;
                }
                Notify(source, "You are not in the impound area");
                return false;
        }

        public static async Task OpenImpound(int source)
        {
                if (IsThrottled(source) || Identity(source) is not string identity || Ped(source) is not long ped || !AtImpound(source, ped))
                {
                        return;
                }

                IReadOnlyList<Vehicle> vehicles = await GetOwnedVehicles(identity);
                if (vehicles.Count == 0)
                {
                        Notify(source, "You do not own any vehicles");
                        return;
                }

                SendList(source, vehicles, "Impound", false, "impound");
        }

        static async Task<Vehicle?> OwnedVehicle(int source, string identity, long vehicleId)
        {
                Vehicle? vehicle = vehicleId > 0 ? await GetVehicle(vehicleId) : null;
                if (vehicle?.Owner == identity)
                {
                        return vehicle;
                }
                Notify(source, "Something went wrong");
                return null;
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
                        await MoveVehicle(spawned.Vehicle, "stored", "outside", Snapshot(entity));
                        SpawnedEntities.Remove(entity);
                        Engine.DeleteEntity(entity);
                }
        }

        public static void WatchLost()
        {
                Timers.Every(2000, async () =>
                {
                        foreach (var (entity, spawned) in SpawnedEntities.Where(pair => !Engine.EntityExists(pair.Key)).ToList())
                        {
                                SpawnedEntities.Remove(entity);
                                if (!await MoveVehicle(spawned.Vehicle, "impound", "outside") || await GetVehicle(spawned.Vehicle) is not Vehicle vehicle)
                                {
                                        continue;
                                }
                                if (GetPlayer(vehicle.Owner) is int owner)
                                {
                                        Notify(owner, $"Your {await VehicleName(owner, vehicle)} [{vehicle.Plate}] was lost and is at the impound");
                                }
                                _ = SendLog($"[VEHICLE] Vehicle #{vehicle.Id} ({vehicle.Model}) [{vehicle.Plate}] was lost and sent to the impound.");
                        }
                });
        }

        public static async Task<string?> PrepareVehicle(int? source, string identity, string model, int asked)
        {
                if (!IsValidModelName(model))
                {
                        Notify(source, "Invalid vehicle model name");
                        return null;
                }

                if (!await KnownModel(source, asked, model))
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

                if (vehicle.Stored != "outside")
                {
                        Notify(source, "This vehicle cannot be parked");
                        return;
                }

                if (!CheckCooldown(source))
                {
                        return;
                }

                if (!SpawnedEntities.TryGetValue(entity, out Spawned still) || still.Vehicle != vehicle.Id || !Engine.EntityExists(entity) || !await MoveVehicle(vehicle.Id, "stored", "outside", Snapshot(entity)))
                {
                        Notify(source, "This vehicle cannot be parked");
                        return;
                }

                SpawnedEntities.Remove(entity);
                Engine.DeleteEntity(entity);

                Notify(source, $"Parked your {await VehicleName(source, vehicle)} [{vehicle.Plate}]");
                _ = SendLog($"[VEHICLE] {DisplayName(source)} ({source}) parked vehicle #{vehicle.Id} ({vehicle.Model}) [{vehicle.Plate}] at {FormatCoords(ped)}.");
        }

        public static async Task SpawnVehicle(int source, long vehicleId)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                if (await OwnedVehicle(source, identity, vehicleId) is not Vehicle vehicle)
                {
                        return;
                }

                if (vehicle.Stored != "stored")
                {
                        Notify(source, "Vehicle is not in storage");
                        return;
                }

                if (Ped(source) is not long ped || !OnFoot(source, ped) || !CheckCooldown(source))
                {
                        return;
                }

                if (!await MoveVehicle(vehicleId, "outside", "stored"))
                {
                        Notify(source, "Vehicle is not in storage");
                        return;
                }

                if (SpawnAhead(source, ped, vehicle.Model) is not long entity)
                {
                        await MoveVehicle(vehicleId, "stored", "outside");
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

                Notify(source, $"Took out your {await VehicleName(source, vehicle)} [{vehicle.Plate}]");
                _ = SendLog($"[VEHICLE] {DisplayName(source)} ({source}) spawned vehicle #{vehicleId} ({vehicle.Model}) [{vehicle.Plate}] at {FormatCoords(ped)}.");
        }

        public static async Task RenameVehicle(int source, long vehicleId, string nickname)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                string name = nickname.Trim();
                if (name.Length > 24 || name.Any(c => char.IsControl(c) || c == '~'))
                {
                        Notify(source, "A nickname is up to 24 characters, without ~");
                        return;
                }

                if (await OwnedVehicle(source, identity, vehicleId) is not Vehicle vehicle)
                {
                        return;
                }

                if (!await SetNickname(vehicleId, name.Length > 0 ? name : null))
                {
                        Notify(source, "Something went wrong");
                        return;
                }

                Notify(source, name.Length > 0 ? $"Renamed your {await VehicleName(source, vehicle with { Nickname = null })} [{vehicle.Plate}] to {name}" : $"Cleared the nickname of your {await VehicleName(source, vehicle with { Nickname = null })} [{vehicle.Plate}]");
                SendList(source, await GetOwnedVehicles(identity), null, false);
        }

        public static async Task ReturnVehicle(int source, long vehicleId)
        {
                if (IsThrottled(source) || Identity(source) is not string identity)
                {
                        return;
                }

                if (Ped(source) is not long ped || !AtImpound(source, ped))
                {
                        return;
                }

                if (await OwnedVehicle(source, identity, vehicleId) is not Vehicle vehicle)
                {
                        return;
                }

                if (vehicle.Stored != "impound")
                {
                        Notify(source, "Vehicle is not impounded");
                        return;
                }

                if (!CheckCooldown(source))
                {
                        return;
                }

                if (!await MoveVehicle(vehicleId, "stored", "impound"))
                {
                        Notify(source, "Vehicle is not impounded");
                        return;
                }

                Notify(source, $"Returned your {await VehicleName(source, vehicle)} [{vehicle.Plate}] from the impound");
                _ = SendLog($"[VEHICLE] {DisplayName(source)} ({source}) returned vehicle #{vehicleId} from impound.");
        }

        public static async Task AdminGiveVehicle(int? source, string model, int playerId)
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

                if (await PrepareVehicle(source, targetIdentity, model, source ?? playerId) is not string plate)
                {
                        return;
                }

                if (await InsertVehicle(plate, targetIdentity, model, "stored") == 0)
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

        public static async Task AdminSetVehicle(int source, string model)
        {
                if (!IsAdmin(source) || Ped(source) is not long ped || !OnFoot(source, ped) || Identity(source) is not string identity)
                {
                        return;
                }

                if (await PrepareVehicle(source, identity, model, source) is not string plate)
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
                        vehicleId = await InsertVehicle(plate, identity, model, "outside");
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

                Notify(source, $"Spawned a {await VehicleName(source, new Vehicle(vehicleId, plate, identity, model, "outside", null))} [{plate}] as yours");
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
