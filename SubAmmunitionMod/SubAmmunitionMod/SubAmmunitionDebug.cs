using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;

namespace SubAmmunitionMod;

internal static class SubAmmunitionDebug
{
	private static string FilePath;

	private static readonly object Sync = new object();

	private static readonly HashSet<string> Once = new HashSet<string>();

	private static readonly ManualLogSource Log = Logger.CreateLogSource("SubAmmunition");

	private const long MaxLogBytes = 20971520L;

	public static bool Enabled { get; private set; }

	public static void Init()
	{
		try
		{
			string directoryName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
			string text = Path.Combine(directoryName ?? "", "debug.ini");
			Enabled = File.Exists(text) && File.ReadAllText(text).IndexOf("Enabled=1", StringComparison.OrdinalIgnoreCase) >= 0;
			if (Enabled)
			{
				FilePath = Path.Combine(directoryName ?? "", "SubAmmunition_debug.log");
				File.WriteAllText(FilePath, "=== SubAmmunition debug " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===\n");
				Log.LogInfo((object)("Debug logging ON -> " + FilePath));
			}
			else
			{
				Log.LogInfo((object)("Debug logging OFF (create " + text + " with 'Enabled=1' to enable)"));
			}
		}
		catch (Exception ex)
		{
			Log.LogError((object)("SubAmmunitionDebug.Init: " + ex));
		}
	}

	public static void Key(string msg)
	{
		Log.LogInfo((object)msg);
		Write(msg);
	}

	public static void Diag(string msg)
	{
		Log.LogInfo((object)msg);
	}

	public static void Trace(string msg)
	{
		Write(msg);
	}

	public static void TraceOnce(string msg)
	{
		if (!Enabled)
		{
			return;
		}
		lock (Sync)
		{
			if (!Once.Add(msg))
			{
				return;
			}
		}
		Write(msg);
	}

	private static void Write(string msg)
	{
		if (!Enabled || string.IsNullOrEmpty(FilePath))
		{
			return;
		}
		try
		{
			lock (Sync)
			{
				if (new FileInfo(FilePath).Length > 20971520)
				{
					string text = FilePath + ".old";
					try
					{
						if (File.Exists(text))
						{
							File.Delete(text);
						}
					}
					catch
					{
					}
					try
					{
						File.Move(FilePath, text);
					}
					catch
					{
					}
				}
				File.AppendAllText(FilePath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
			}
		}
		catch
		{
		}
	}
}
