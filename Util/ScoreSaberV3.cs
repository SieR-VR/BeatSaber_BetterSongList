using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace BetterSongList.Util {
	internal sealed class ScoreSaberV3 {
		public const string Name = "ScoreSaber PPv3";
		static readonly HttpClient client = new HttpClient {
			BaseAddress = new Uri("https://scoresaber.com/api/v2/"),
			Timeout = TimeSpan.FromSeconds(10)
		};

		// Accessed from Unity's main thread. Each curve belongs to one leaderboard.
		static readonly Dictionary<string, ScoreSaberV3> cache = new Dictionary<string, ScoreSaberV3>();
		readonly DateTime expires = DateTime.UtcNow.AddMinutes(30);
		public float Stars { get; private set; }
		double maxPP;
		double[][] curve;

		static async Task<JObject> Get(string path, CancellationToken token) {
			using(var response = await client.GetAsync(path, token).ConfigureAwait(false)) {
				if(response.StatusCode == HttpStatusCode.NotFound)
					return null;
				response.EnsureSuccessStatusCode();
				return JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
			}
		}

		public static async Task<ScoreSaberV3> Load(string hash, string characteristic, int difficulty, CancellationToken token) {
			var key = $"{hash.ToUpperInvariant()}/Solo{Uri.EscapeDataString(characteristic)}/{difficulty}";
			if(cache.TryGetValue(key, out var cached) && cached.expires > DateTime.UtcNow)
				return cached;

			await Task.Delay(250, token);
			var board = await Get($"leaderboards/hash/{key}?realmId=2", token);
			var result = new ScoreSaberV3();
			var realm = board?["realm"];
			if((int?)realm?["realmId"] == 2 && (string)realm["leaderboardStatus"] == "RANKED") {
				result.Stars = (float)realm["stars"];
				var data = await Get($"realms/2/pp-curve?leaderboardId={(int)board["id"]}", token);
				if(data != null) {
					result.maxPP = (double)data["maxPP"];
					result.curve = data["curve"].ToObject<double[][]>();
				}
			}
			token.ThrowIfCancellationRequested();
			if(cache.Count >= 256)
				cache.Clear();
			cache[key] = result;
			return result;
		}

		public double? Estimate(double accuracy) {
			if(curve == null || curve.Length < 2 || maxPP <= 0)
				return null;
			// ScoreSaber returns descending accuracy / multiplier pairs.
			for(int i = 1; i < curve.Length; i++) {
				var high = curve[i - 1];
				var low = curve[i];
				if(accuracy >= low[0] && accuracy <= high[0] && high[0] > low[0]) {
					var t = (accuracy - low[0]) / (high[0] - low[0]);
					return maxPP * (low[1] + t * (high[1] - low[1]));
				}
			}
			return null;
		}
	}
}
