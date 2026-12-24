using static RageParking.Utils;
using static RageParking.ParkingDatabase;

namespace RageParking;

public sealed class Main : IResource
{
        public void Start()
        {
                Timers.After(0, async () =>
                {
                        try
                        {
                                await Database.ExecuteAsync("CREATE TABLE IF NOT EXISTS parking_vehicles (id INTEGER PRIMARY KEY, plate TEXT NOT NULL UNIQUE, owner TEXT NOT NULL, model TEXT NOT NULL, type TEXT NOT NULL DEFAULT 'automobile', properties TEXT, stored TEXT NOT NULL DEFAULT 'stored', nickname TEXT)");
                                if (await Count("SELECT COUNT(*) FROM pragma_table_info('parking_vehicles') WHERE name = 'nickname'") == 0)
                                {
                                        await Database.ExecuteAsync("ALTER TABLE parking_vehicles ADD COLUMN nickname TEXT");
                                }
                                await Database.ExecuteAsync("CREATE INDEX IF NOT EXISTS parking_vehicles_owner_key ON parking_vehicles (owner)");
                                await Database.ExecuteAsync("CREATE INDEX IF NOT EXISTS parking_vehicles_stored_key ON parking_vehicles (stored)");
                                long reset = (await Database.ExecuteAsync("UPDATE parking_vehicles SET stored = 'stored' WHERE stored = 'outside'")).Changes;
                                Log.Print($"Loaded {await Count("SELECT COUNT(*) FROM parking_vehicles")} vehicle(s).");
                                if (reset > 0)
                                {
                                        Log.Print($"Reset {reset} ghost vehicle(s) to stored.");
                                }
                        }
                        catch (DatabaseException exception)
                        {
                                Log.Error("could not read parking_vehicles: " + exception.Message);
                        }
                });

                Engine.On("playerLeave", args => Guard(null, async () =>
                {
                        int player = Engine.Argument<int>(args, 0);
                        Cooldowns.Remove(player);
                        LastRequest.Remove(player);
                        foreach (var (entity, spawned) in Garage.SpawnedEntities.Where(pair => pair.Value.Player == player).ToList())
                        {
                                Garage.SpawnedEntities.Remove(entity);
                                Engine.DeleteEntity(entity);
                                await SetVehicleStatusAtomic(spawned.Vehicle, STORED, OUTSIDE);
                        }
                }));

                Engine.OnClient("Parking::Server::Return", (player, args) => Guard(player, () => Garage.ReturnVehicle(player, Engine.Argument<long>(args, 0))));

                Engine.OnClient("Parking::Server::Spawn", (player, args) => Guard(player, () => Garage.SpawnVehicle(player, Engine.Argument<long>(args, 0))));

                Engine.OnClient("Parking::Server::Rename", (player, args) => Guard(player, () => Garage.RenameVehicle(player, Engine.Argument<long>(args, 0), Engine.Argument<object?>(args, 1) as string ?? "")));

                ParkingCommands.Register();

                ParkingExports.Register();
        }
}
