using static RageParking.Utils;

namespace RageParking;

internal static class ParkingCommands
{
        public static void Register()
        {
                Command(["list", "vg"], "View a list of your owned vehicles.", (args, source) => source is int player ? Garage.ListVehicles(player) : InGame());

                Command(["park", "vp"], "Store a vehicle into your personal garage.", (args, source) => source is int player ? Garage.ParkVehicle(player) : InGame());

                Command(["addveh"], "Create a new vehicle and grant it to the target player: addveh <model> <playerId> [type]", (args, source) => Garage.AdminGiveVehicle(source, Word(args, 0), PlayerId(Word(args, 1)), Word(args, 2) is { Length: > 0 } type ? type : "automobile"));

                Command(["deleteveh", "delveh"], "Delete a vehicle from the database and the owner's personal garage: deleteveh <plate>", (args, source) => Garage.AdminDeleteVehicle(source, Word(args, 0).ToUpperInvariant()));

                Command(["admincar", "acar"], "Create a new vehicle and set it as owned: admincar <model> [type]", (args, source) => source is int player ? Garage.AdminSetVehicle(player, Word(args, 0), Word(args, 1) is { Length: > 0 } type ? type : "automobile") : InGame());

                Command(["alist", "avg"], "View a list of the target player's owned vehicles: alist <playerId>", (args, source) => source is int player ? Garage.AdminViewVehicles(player, PlayerId(Word(args, 0))) : InGame());
        }

        static void Command(string[] names, string help, Func<string[], int?, Task> run)
        {
                foreach (string name in names)
                {
                        Engine.RegisterCommand(name, new Engine.CommandOptions(help), (args, raw, source, invoker) => Guard(source, () => run(args, source)));
                }
        }
}
