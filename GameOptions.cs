using System.Text.Json;

namespace FlappyBirds
{
    internal enum GameTheme
    {
        Day,
        Sunset,
        Midnight
    }

    internal enum BirdSkin
    {
        Classic,
        Ocean,
        Rose,
        Mint
    }

    internal sealed class GameOptions
    {
        public GameTheme Theme { get; set; } = GameTheme.Day;
        public BirdSkin BirdSkin { get; set; } = BirdSkin.Classic;

        private static string OptionsPath
        {
            get
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FlappyBirds");
                return Path.Combine(directory, "options.json");
            }
        }

        public static GameOptions Load()
        {
            try
            {
                if (!File.Exists(OptionsPath))
                {
                    return new GameOptions();
                }

                GameOptions? options = JsonSerializer.Deserialize<GameOptions>(
                    File.ReadAllText(OptionsPath));

                if (options is null ||
                    !Enum.IsDefined(options.Theme) ||
                    !Enum.IsDefined(options.BirdSkin))
                {
                    return new GameOptions();
                }

                return options;
            }
            catch
            {
                return new GameOptions();
            }
        }

        public void Save()
        {
            try
            {
                string? directory = Path.GetDirectoryName(OptionsPath);
                if (directory is not null)
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(
                    OptionsPath,
                    JsonSerializer.Serialize(this, new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }));
            }
            catch
            {
                // The game remains playable if preferences cannot be saved.
            }
        }
    }
}
