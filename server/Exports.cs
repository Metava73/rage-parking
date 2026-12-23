using static RageParking.Utils;
using static RageParking.ParkingDatabase;

namespace RageParking;

internal static class ParkingExports
{
        public static void Register()
        {
                Exports.Add("impoundVehicle", async arguments =>
                {
                        if (await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle)
                        {
                                return (object?)false;
                        }
                        await SetVehicleStatus(vehicle.Id, IMPOUND);
                        Garage.RemoveSpawned(vehicle.Id);
                        return true;
                });

                Exports.Add("getVehicleByPlate", async arguments => (object?)(await FindByPlate(Engine.Argument<object?>(arguments, 0)))?.ToWire());

                Exports.Add("getPlayerVehicles", async arguments => Identity(Engine.Argument<object?>(arguments, 0)) is string identity ? (object?)(await GetOwnedVehicles(identity)).Select(vehicle => (object?)vehicle.ToWire()).ToArray() : Array.Empty<object?>());

                Exports.Add("setVehicleStatus", async arguments =>
                {
                        string? status = Engine.Argument<object?>(arguments, 1) as string;
                        if (status is not (STORED or OUTSIDE or IMPOUND) || await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle)
                        {
                                return (object?)false;
                        }
                        await SetVehicleStatus(vehicle.Id, status);
                        long? registered = status == OUTSIDE && Engine.Argument<object?>(arguments, 2) is long entity && Engine.GetEntityType(entity) == "vehicle" ? entity : null;
                        long? tracked = Garage.FindSpawnedEntity(vehicle.Id);
                        if (tracked != null && tracked != registered && (status != OUTSIDE || registered != null))
                        {
                                Garage.RemoveSpawned(vehicle.Id);
                        }
                        if (registered is long made)
                        {
                                Garage.SpawnedEntities[made] = new Spawned(vehicle.Id, (int)(Engine.GetEntityDimension(made) ?? 0));
                        }
                        return true;
                });

                Exports.Add("isVehicleOutside", async arguments => (object?)((await FindByPlate(Engine.Argument<object?>(arguments, 0)))?.Stored == OUTSIDE));

                Exports.Add("addVehicle", async arguments =>
                {
                        string model = Engine.Argument<object?>(arguments, 1) as string ?? "";
                        string type = Engine.Argument<object?>(arguments, 2) as string ?? "automobile";
                        object? target = Engine.Argument<object?>(arguments, 0);
                        if (Identity(target) is not string identity || !IsValidModelName(model) || !IsValidVehicleType(type) || (target is long or int && !await KnownModel(null, Convert.ToInt32(target), model)) || await Garage.IsGarageFull(identity) || await Garage.GenerateUniquePlate() is not string plate)
                        {
                                return (object?)null;
                        }
                        long id = await InsertVehicle(plate, identity, model, type);
                        return id != 0 ? new Dictionary<string, object?> { ["id"] = id, ["plate"] = plate } : null;
                });

                Exports.Add("removeVehicle", async arguments =>
                {
                        if (await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle || !await DeleteVehicle(vehicle.Plate))
                        {
                                return (object?)false;
                        }
                        Garage.RemoveSpawned(vehicle.Id);
                        return true;
                });

                Exports.Add("setVehicleOwner", async arguments =>
                {
                        if (Identity(Engine.Argument<object?>(arguments, 1)) is not string identity || await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle)
                        {
                                return (object?)false;
                        }
                        if (vehicle.Owner == identity)
                        {
                                return true;
                        }
                        return !await Garage.IsGarageFull(identity) && await Changed("UPDATE parking_vehicles SET owner = ? WHERE id = ?", identity, vehicle.Id);
                });
        }
}
