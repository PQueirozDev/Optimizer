using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace PQueirozOptimizer.NotebookEnergy;

internal static class TaskbarController
{
	private delegate bool EnumProc(nint h, nint l);

	private const string Family = "28017CharlesMilette.TranslucentTB_v826wp6bftszj";

	private const string AppUserModelId = "28017CharlesMilette.TranslucentTB_v826wp6bftszj!TranslucentTB";

	private const string ProcName = "TranslucentTB";

	private static readonly object Gate = new object();

	private static DateTime _lastStart = DateTime.MinValue;

	private static string PackageDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "28017CharlesMilette.TranslucentTB_v826wp6bftszj");

	public static bool Installed => Directory.Exists(PackageDir);

	public static bool Running
	{
		get
		{
			var processes = Process.GetProcessesByName(ProcName);
			try { return processes.Length != 0; }
			finally { foreach (var process in processes) process.Dispose(); }
		}
	}

	private const string StartupKey = "Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\SystemAppData\\" + Family + "\\TranslucentTB";

	private const string HideTrayLine = "  \"hide_tray\": true,\r\n";

	/// <summary>
	/// Decide o que fazer com a inicialização própria do TranslucentTB (2 = ligada, 1 = desligada). Só é desligada
	/// quando este app passa a abri-lo junto com o Windows, e volta quando deixa de fazer isso.
	/// </summary>
	internal static (int? Write, bool Taken) PlanStartup(bool manage, int? state, bool taken) =>
		manage ? (state == 2 ? (1, true) : (null, taken)) : taken ? (state == 1 ? 2 : null, false) : (null, false);

	/// <summary>Assume ou devolve a inicialização e o ícone do TranslucentTB conforme as opções do painel.</summary>
	public static void SyncStartup(Config cfg)
	{
		if (!Installed)
		{
			return;
		}
		lock (Gate)
		{
			bool manage = cfg.StartWithWindows && cfg.TransparentTaskbar;
			bool changed = false;
			try
			{
				using RegistryKey key = Registry.CurrentUser.CreateSubKey(StartupKey);
				var (write, taken) = PlanStartup(manage, key.GetValue("State") as int?, cfg.TaskbarStartupTaken);
				if (write is int state) key.SetValue("State", state, RegistryValueKind.DWord);
				changed = taken != cfg.TaskbarStartupTaken;
				cfg.TaskbarStartupTaken = taken;

				string path = Path.Combine(PackageDir, "RoamingState", "settings.json");
				if (manage != cfg.TaskbarTrayHidden && File.Exists(path))
				{
					string text = File.ReadAllText(path);
					if (manage && !text.Contains("\"hide_tray\""))
					{
						int schema = text.IndexOf("\"$schema\"", StringComparison.Ordinal);
						int line = schema >= 0 ? text.IndexOf('\n', schema) : -1;
						if (line > 0)
						{
							File.WriteAllText(path, text.Insert(line + 1, HideTrayLine));
							cfg.TaskbarTrayHidden = changed = true;
						}
					}
					else if (!manage)
					{
						if (text.Contains(HideTrayLine)) File.WriteAllText(path, text.Replace(HideTrayLine, ""));
						cfg.TaskbarTrayHidden = false;
						changed = true;
					}
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
			{
				// Opcional: sem acesso ao TranslucentTB, o modo de energia continua funcionando
			}
			if (changed)
			{
				try { cfg.Save(); }
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
			}
		}
	}

	public static void Enforce(bool transparent)
	{
		if (!Installed)
		{
			return;
		}
		lock (Gate)
		{
			if (transparent && !Running)
			{
				if (!((DateTime.Now - _lastStart).TotalSeconds < 10.0))
				{
					_lastStart = DateTime.Now;
					Start();
				}
			}
			else if (!transparent && Running)
			{
				Stop();
			}
		}
	}

	private static void Start()
	{
		try
		{
			Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\28017CharlesMilette.TranslucentTB_v826wp6bftszj!TranslucentTB")
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch
		{
		}
	}

	private static void Stop()
	{
		Process[] processesByName = Process.GetProcessesByName("TranslucentTB");
		foreach (Process process in processesByName)
		{
			using (process)
			{
				nint num = FindWindowOf((uint)process.Id, "TrayWindow");
				if (num != IntPtr.Zero)
				{
					PostMessage(num, 16u, IntPtr.Zero, IntPtr.Zero);
				}
				try
				{
					if (!process.WaitForExit(3000))
					{
						process.Kill();
					}
				}
				catch
				{
				}
			}
		}
	}

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc p, nint l);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint h, out uint pid);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(nint h, StringBuilder s, int n);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(nint h, uint m, nint w, nint l);

	private static nint FindWindowOf(uint pid, string cls)
	{
		nint found = IntPtr.Zero;
		EnumWindows(delegate(nint h, nint _)
		{
			GetWindowThreadProcessId(h, out var pid2);
			if (pid2 == pid)
			{
				StringBuilder stringBuilder = new StringBuilder(256);
				GetClassName(h, stringBuilder, 256);
				if (stringBuilder.ToString() == cls)
				{
					found = h;
					return false;
				}
			}
			return true;
		}, IntPtr.Zero);
		return found;
	}
}
