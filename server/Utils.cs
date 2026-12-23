using System.Text.Json;
using System.Text.RegularExpressions;
using static RageParking.ParkingDatabase;

namespace RageParking;

internal sealed record GarageConfig(long StoreCost, long RetrieveCost, long MaxVehicles);

internal sealed record ImpoundLocation(float X, float Y, float Z, float Radius);

internal sealed record ImpoundConfig(long Cost, ImpoundLocation Location);

internal sealed record ParkingConfig(GarageConfig Garage, ImpoundConfig Impound, long Cooldown, string Webhook);

internal static class Utils
{
        public static readonly HashSet<int> Cooldowns = new();
        public static readonly Dictionary<int, long> LastRequest = new();

        public static readonly string[] VehicleTypes = ["automobile", "bike", "boat", "heli", "plane", "submarine", "trailer", "train"];

        public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

        public static readonly ParkingConfig Config = JsonSerializer.Deserialize<ParkingConfig>(Resources.LoadFile(Resource.Name, "static/config.json") ?? throw new InvalidOperationException("static/config.json could not be read"), Json) ?? throw new InvalidOperationException("static/config.json is empty");

        public static string? Identity(object? target)
        {
                if (target is long or int)
                {
                        return Engine.GetPlayerIdentifier(Convert.ToInt32(target), "key") is { Length: > 0 } identity ? identity : null;
                }
                return target is string text && text.Trim() is { Length: > 0 and <= 64 } trimmed ? trimmed : null;
        }

        public static string DisplayName(int source) => Engine.GetPlayerName(source) is { Length: > 0 } name ? name : source.ToString();

        public static void Notify(int? source, string text)
        {
                if (source is int player)
                {
                        Engine.EmitClient(player, "Parking::Client::Notify", text);
                        return;
                }
                Log.Print(text);
        }

        public static string FormatCoords(long netId) => Engine.GetEntityCoords(netId) is Vector3 at ? $"{at.X:F2} {at.Y:F2} {at.Z:F2}" : "an unknown place";

        public static async Task Guard(int? source, Func<Task> action)
        {
                try
                {
                        await action();
                }
                catch (Exception exception)
                {
                        Log.Error(exception.Message);
                        Notify(source, "Something went wrong, please try again");
                }
        }

        public static bool IsValidModelName(string model) => Regex.IsMatch(model, "^[a-zA-Z0-9_]{1,30}$");

        public static bool IsValidVehicleType(string type) => VehicleTypes.Contains(type);

        public static async Task SendLog(string message)
        {
                if (!Config.Webhook.StartsWith("https://discord.com/api/webhooks/", StringComparison.Ordinal))
                {
                        return;
                }
                string body = JsonSerializer.Serialize(new Dictionary<string, object> { ["username"] = Resource.Name, ["allowed_mentions"] = new Dictionary<string, string[]> { ["parse"] = [] }, ["content"] = $"**[{DateTime.Now:MM/dd/yyyy HH:mm:ss}]** {message}" });
                try
                {
                        await Http.Request(Config.Webhook, new HttpOptions { Method = "POST", Headers = new Dictionary<string, string> { ["Content-Type"] = "application/json" }, Body = body, TimeoutMs = 5000 });
                }
                catch (Exception exception)
                {
                        Log.Warn("the webhook could not be reached: " + exception.Message);
                }
        }

        public static bool IsAdmin(int? source)
        {
                if (source is not int player || Players.Admin(player))
                {
                        return true;
                }
                Notify(source, "You do not have permission to use this command");
                return false;
        }

        public static long? Ped(int? source)
        {
                long? ped = source is int player ? Engine.GetPlayerPed(player) : null;
                if (ped == null)
                {
                        Notify(source, "Could not find your character");
                }
                return ped;
        }

        public static async Task<bool> KnownModel(int? source, int asked, string model)
        {
                object? known = null;
                try
                {
                        known = await Engine.CallClient(asked, new Engine.CallOptions("Parking::Client::Model", 5000), model);
                }
                catch (Exception exception)
                {
                        Log.Warn($"could not ask player {asked} whether {model} is a vehicle: {exception.Message}");
                }
                if (known is long answer && answer == 1)
                {
                        return true;
                }
                Notify(source, known is long loading && loading == -1 ? "The vehicle list is still loading, try again in a moment" : known == null ? "Could not check the vehicle model, try again" : $"There is no vehicle called {model}");
                return false;
        }

        public static Task InGame()
        {
                Notify(null, "This command is used in the game");
                return Task.CompletedTask;
        }

        public static string Word(string[] args, int index) => index < args.Length ? args[index] : "";

        public static int PlayerId(string word) => int.TryParse(word, out int id) && id > 0 ? id : 0;

        public static async Task<Vehicle?> FindByPlate(object? plate) => plate is string text && text.Trim() is { Length: > 0 } trimmed ? await GetVehicleByPlate(trimmed) : null;

        public static bool CheckCooldown(int source)
        {
                if (!Cooldowns.Add(source))
                {
                        Notify(source, "Please wait before performing another vehicle action");
                        return false;
                }
                Timers.After(Config.Cooldown, () => Cooldowns.Remove(source));
                return true;
        }

        public static bool IsThrottled(int source)
        {
                long now = Environment.TickCount64;
                if (now - LastRequest.GetValueOrDefault(source) < 500)
                {
                        return true;
                }
                LastRequest[source] = now;
                return false;
        }
}
