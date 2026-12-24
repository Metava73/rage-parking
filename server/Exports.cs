using static RageParking.Utils;
using static RageParking.Database;

namespace RageParking;

internal static class Exports
{
        public static void Register()
        {
                Dotnet.Server.Exports.Add("impoundVehicle", async arguments =>
                {
                        if (await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle)
                        {
                                return (object?)false;
                        }
                        await SetVehicleStatus(vehicle.Id, StatusImpound);
                        Garage.RemoveSpawned(vehicle.Id);
                        return true;
                });

                Dotnet.Server.Exports.Add("getVehicleByPlate", async arguments => (object?)(await FindByPlate(Engine.Argument<object?>(arguments, 0)))?.ToWire());

                Dotnet.Server.Exports.Add("getPlayerVehicles", async arguments => Identity(Engine.Argument<object?>(arguments, 0)) is string identity ? (object?)(await GetOwnedVehicles(identity)).Select(vehicle => (object?)vehicle.ToWire()).ToArray() : Array.Empty<object?>());

                Dotnet.Server.Exports.Add("setVehicleStatus", async arguments =>
                {
                        string? status = Engine.Argument<object?>(arguments, 1) as string;
                        if (status is not (StatusStored or StatusOutside or StatusImpound) || await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle)
                        {
                                return (object?)false;
                        }
                        await SetVehicleStatus(vehicle.Id, status);
                        long? registered = status == StatusOutside && Engine.Argument<object?>(arguments, 2) is long entity && Engine.GetEntityType(entity) == "vehicle" ? entity : null;
                        long? tracked = Garage.FindSpawnedEntity(vehicle.Id);
                        if (tracked != null && tracked != registered && (status != StatusOutside || registered != null))
                        {
                                Garage.RemoveSpawned(vehicle.Id);
                        }
                        if (registered is long made)
                        {
                                Garage.SpawnedEntities[made] = new Spawned(vehicle.Id, GetPlayer(vehicle.Owner) ?? 0);
                        }
                        return true;
                });

                Dotnet.Server.Exports.Add("isVehicleOutside", async arguments => (object?)((await FindByPlate(Engine.Argument<object?>(arguments, 0)))?.Stored == StatusOutside));

                Dotnet.Server.Exports.Add("addVehicle", async arguments =>
                {
                        string model = Engine.Argument<object?>(arguments, 1) as string ?? "";
                        string type = Engine.Argument<object?>(arguments, 2) as string ?? "automobile";
                        object? target = Engine.Argument<object?>(arguments, 0);
                        if (Identity(target) is not string identity || await Garage.PrepareVehicle(null, identity, model, type, target is long or int ? Convert.ToInt32(target) : null) is not string plate)
                        {
                                return (object?)null;
                        }
                        long id = await InsertVehicle(plate, identity, model, type, StatusStored);
                        return id != 0 ? new Dictionary<string, object?> { ["id"] = id, ["plate"] = plate } : null;
                });

                Dotnet.Server.Exports.Add("removeVehicle", async arguments =>
                {
                        if (await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle || !await DeleteVehicle(vehicle.Plate))
                        {
                                return (object?)false;
                        }
                        Garage.RemoveSpawned(vehicle.Id);
                        return true;
                });

                Dotnet.Server.Exports.Add("setVehicleOwner", async arguments =>
                {
                        if (Identity(Engine.Argument<object?>(arguments, 1)) is not string identity || await FindByPlate(Engine.Argument<object?>(arguments, 0)) is not Vehicle vehicle)
                        {
                                return (object?)false;
                        }
                        if (vehicle.Owner == identity)
                        {
                                return true;
                        }
                        return !await Garage.IsGarageFull(identity) && await SetOwner(vehicle.Id, identity);
                });
        }
}
