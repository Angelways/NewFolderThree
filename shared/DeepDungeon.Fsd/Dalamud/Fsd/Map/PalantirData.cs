using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using DeepDungeon.Fsd.Core;

namespace DeepDungeon.Fsd.Dalamud.Map
{
	/// <summary>
	/// Provides built-in static Deep Dungeon trap and hoard candidate markers for all supported territories.
	/// Completely self-contained without requiring the external Palantir plugin or Microsoft.Data.Sqlite.
	/// </summary>
	public static class PalantirData
	{
		private const string EmbeddedResourceName = "Fsd.BuiltinDeepDungeonMarkers.json.gz";
		private static readonly object _lock = new();

		private static bool _loaded;
		private static readonly Dictionary<ushort, List<Marker>> _markersByTerritory = new();

		private static ushort _lastTerritory;
		private static bool _lastFetchSucceeded;

		private readonly record struct Marker(byte Type, float X, float Y, float Z);

		public static void OnEnterDeepDungeon()
		{
			lock (_lock)
			{
				EnsureLoaded_NoLock();
				var terr = (ushort)Service.ClientState.TerritoryType;
				_lastTerritory = terr;
				_lastFetchSucceeded = _markersByTerritory.TryGetValue(terr, out var list) && list.Count > 0;
			}
		}

		public static List<Vector3> GetTrapPositionsCurrentTerritory()
		{
			return GetPositionsCurrentTerritory(includeTraps: true, includeHoards: false);
		}

		public static List<Vector3> GetCandidatePositionsCurrentTerritory()
		{
			return GetPositionsCurrentTerritory(includeTraps: true, includeHoards: true);
		}

		public static List<Vector3> GetCandidatePositionsForTerritory(ushort territoryId)
		{
			lock (_lock)
			{
				EnsureLoaded_NoLock();
				return CollectPositions_NoLock(territoryId, includeTraps: true, includeHoards: true);
			}
		}

		public static int GetLoadedTerritoryCount()
		{
			lock (_lock)
			{
				EnsureLoaded_NoLock();
				return _markersByTerritory.Count;
			}
		}

		private static List<Vector3> GetPositionsCurrentTerritory(bool includeTraps, bool includeHoards)
		{
			lock (_lock)
			{
				EnsureLoaded_NoLock();
				return CollectPositions_NoLock(_lastTerritory, includeTraps, includeHoards);
			}
		}

		private static List<Vector3> CollectPositions_NoLock(ushort territoryId, bool includeTraps, bool includeHoards)
		{
			var result = new List<Vector3>();
			if (territoryId != 0 && _markersByTerritory.TryGetValue(territoryId, out var list))
			{
				for (int i = 0; i < list.Count; i++)
				{
					var m = list[i];
					if ((m.Type == 1 && includeTraps) || (m.Type == 2 && includeHoards))
					{
						if (PalantirImportPolicy.GetQuarantineReason(territoryId, m.X, m.Y, m.Z) != null)
							continue;
						result.Add(new Vector3(m.X, m.Y, m.Z));
					}
				}
			}
			return result;
		}

		private static void EnsureLoaded_NoLock()
		{
			if (_loaded)
				return;
			_loaded = true;

			try
			{
				using Stream? stream = typeof(PalantirData).Assembly.GetManifestResourceStream(EmbeddedResourceName);
				if (stream == null)
				{
					Service.Log?.Warning($"[BuiltinMarkers] Embedded resource '{EmbeddedResourceName}' was not found.");
					return;
				}

				using var gz = new GZipStream(stream, CompressionMode.Decompress);
				using var doc = JsonDocument.Parse(gz);
				int totalMarkers = 0;
				foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
				{
					if (!ushort.TryParse(prop.Name, NumberStyles.None, CultureInfo.InvariantCulture, out ushort terr))
						continue;
					if (prop.Value.ValueKind != JsonValueKind.Array)
						continue;

					var list = new List<Marker>(prop.Value.GetArrayLength());
					foreach (JsonElement item in prop.Value.EnumerateArray())
					{
						if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 4)
							continue;
						int typeVal = item[0].GetInt32();
						if (typeVal is not (1 or 2))
							continue;
						float x = item[1].GetSingle();
						float y = item[2].GetSingle();
						float z = item[3].GetSingle();
						if (PalantirImportPolicy.GetQuarantineReason(terr, x, y, z) != null)
							continue;
						list.Add(new Marker((byte)typeVal, x, y, z));
					}

					if (list.Count > 0)
					{
						_markersByTerritory[terr] = list;
						totalMarkers += list.Count;
					}
				}

				Service.Log?.Info($"[BuiltinMarkers] Loaded {totalMarkers} built-in Deep Dungeon markers across {_markersByTerritory.Count} territories.");
			}
			catch (Exception ex)
			{
				Service.Log?.Error($"[BuiltinMarkers] Failed to load built-in marker resource: {ex}");
			}
		}

		// Built-in static markers never fail external Palantir fetches.
		public static bool LastFetchFailedForCurrentTerritory => false;

		public static bool HasMarkersForCurrentTerritory
		{
			get
			{
				lock (_lock)
				{
					EnsureLoaded_NoLock();
					return _lastTerritory != 0 &&
					       _markersByTerritory.TryGetValue(_lastTerritory, out var list) &&
					       list.Count > 0;
				}
			}
		}
	}
}
