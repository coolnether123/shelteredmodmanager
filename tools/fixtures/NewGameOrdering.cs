using System;
using System.Reflection;
using ModAPI.Core;

public static class NewGameOrdering
{
    public sealed class ModData
    {
        public static int Constructions;
        public int Value = 7;
        public ModData() { Constructions++; }
    }

    public static int Main()
    {
        Assembly api = typeof(ISaveSystem).Assembly;
        Type pluginManager = api.GetType("ModAPI.Core.PluginManager", true);
        object plugins = pluginManager.GetMethod("getInstance").Invoke(null, null);
        MethodInfo newGame = pluginManager.GetMethod("OnNewGame");
        EventInfo newGameEvent = pluginManager.GetEvent("OnNewGameEvent");
        var saveType = api.GetType("ModAPI.Persistence.SaveSystemImpl", true);
        var saves = (ISaveSystem)saveType.GetMethod("GetForMod", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { "test.new-game" });
        int invalid = 0;
        foreach (string key in new[] { null, "" })
        {
            try { saves.RegisterModData<ModData>(key); }
            catch (ArgumentException ex)
            {
                if (ex.ParamName == "key")
                    invalid++;
            }
        }
        if (invalid != 2 || ModData.Constructions != 0)
        {
            Console.Error.WriteLine("FAIL RegisterModData must reject null and empty keys before construction.");
            return 1;
        }
        Console.WriteLine("RegisterModData empty key: 2 passed, 0 failed.");
        var data = saves.RegisterModData<ModData>("fixture");
        int observed = -1;
        int calls = 0;
        Action subscriber = delegate
        {
            calls++;
            observed = data.Value;
            data.Value = 25;
        };
        newGameEvent.AddEventHandler(null, subscriber);
        try
        {
            for (int game = 1; game <= 2; game++)
            {
                data.Value = 90 + game;
                newGame.Invoke(plugins, null);
                if (observed != 7 || data.Value != 25 || calls != game)
                {
                    Console.Error.WriteLine("FAIL New Game {0}: callback read {1}, final value {2}, calls {3}",
                        game, observed, data.Value, calls);
                    return 1;
                }
            }
            Console.WriteLine("New Game dispatch order: 2 passed, 0 failed.");
            return 0;
        }
        finally
        {
            newGameEvent.RemoveEventHandler(null, subscriber);
        }
    }
}
