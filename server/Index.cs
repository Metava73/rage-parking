using static RageParking.Utils;
using static RageParking.Database;

namespace RageParking;

public sealed class Index : IResource
{
        public void Start()
        {
                Timers.After(0, async () =>
                {
                        try
                        {
                                (long vehicles, long reset) = await Prepare();
                                Log.Print($"Loaded {vehicles} vehicle(s).");
                                if (reset > 0)
                                {
                                        Log.Print($"Reset {reset} ghost vehicle(s) to stored.");
                                }
                        }
                        catch (DatabaseException exception)
                        {
                                Log.Error("Could not read parking_vehicles: " + exception.Message);
                        }
                });

                Engine.On("playerLeave", args => Guard(null, () =>
                {
                        int player = Engine.Argument<int>(args, 0);
                        Cooldowns.Remove(player);
                        LastRequest.Remove(player);
                        return Garage.ReleaseAll(player);
                }));

                Engine.OnClient("Parking::Server::Return", (player, args) => Guard(player, () => Garage.ReturnVehicle(player, Engine.Argument<long>(args, 0))));

                Engine.OnClient("Parking::Server::Spawn", (player, args) => Guard(player, () => Garage.SpawnVehicle(player, Engine.Argument<long>(args, 0))));

                Engine.OnClient("Parking::Server::Rename", (player, args) => Guard(player, () => Garage.RenameVehicle(player, Engine.Argument<long>(args, 0), Engine.Argument<object?>(args, 1) as string ?? "")));

                Garage.WatchLost();

                Commands.Register();

                Exports.Register();
        }
}
