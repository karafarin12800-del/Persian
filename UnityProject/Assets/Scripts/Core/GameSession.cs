using UnityEngine;
using UnityEngine.SceneManagement;

public class GameSession : MonoBehaviour
{
    public static GameSession Instance { get; private set; }

    [Header("Match")]
    [SerializeField] private bool useMissionTimer = false;
    [SerializeField] private float missionTime = 300f;

    public int EnemiesDefeated { get; private set; }
    public int Score { get; private set; }
    public int CurrentWave { get; private set; } = 1;
    public float TimeRemaining { get; private set; }
    public bool IsRunning { get; private set; }
    public bool IsFinished { get; private set; }
    public bool PlayerWon { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        ResetMatch();
    }

    private void Update()
    {
        if (!IsRunning || IsFinished || !useMissionTimer) return;
        TimeRemaining = Mathf.Max(0f, TimeRemaining - Time.deltaTime);
        if (TimeRemaining <= 0f) EndMission(false);
    }

    public void ResetMatch()
    {
        Time.timeScale = 1f;
        EnemiesDefeated = 0;
        Score = 0;
        CurrentWave = 1;
        TimeRemaining = missionTime;
        IsRunning = true;
        IsFinished = false;
        PlayerWon = false;
    }

    public void SetWave(int wave)
    {
        CurrentWave = Mathf.Max(1, wave);
    }

    public void RegisterEnemyDefeated()
    {
        if (IsFinished) return;
        EnemiesDefeated++;
        Score += 10;
        PlayerRankProgression.RegisterKill();
    }

    public void AddScore(int value)
    {
        if (IsFinished) return;
        Score += Mathf.Max(0, value);
    }

    public void EndMission(bool won)
    {
        if (IsFinished) return;
        IsFinished = true;
        PlayerWon = won;
        IsRunning = false;
        PlayerRankProgression.RecordMatch(won, Score, EnemiesDefeated);
        Time.timeScale = 0f;
    }

    public void RestartMission()
    {
        Time.timeScale = 1f;
        ResetMatch();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void QuitToMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(0);
    }
}

/// <summary>
/// Offline persistent player ranking. XP is earned from confirmed enemy defeats,
/// mission results and story rescue objectives. This is a local career rank,
/// not a network leaderboard position.
/// </summary>
public static class PlayerRankProgression
{
    private static readonly int[] Thresholds = { 0, 250, 700, 1500, 3000, 5500, 9000, 14000 };
    private static readonly string[] RankNames =
    {
        "RECRUIT", "PRIVATE", "CORPORAL", "SERGEANT",
        "LIEUTENANT", "CAPTAIN", "COMMANDER", "LEGEND"
    };

    public static int Experience => Mathf.Max(0, PlayerPrefs.GetInt("PW.RankXP", 0));
    public static int TotalKills => Mathf.Max(0, PlayerPrefs.GetInt("PW.TotalKills", 0));
    public static int MatchesPlayed => Mathf.Max(0, PlayerPrefs.GetInt("PW.MatchesPlayed", 0));
    public static int MatchesWon => Mathf.Max(0, PlayerPrefs.GetInt("PW.MatchesWon", 0));

    public static int RankIndex
    {
        get
        {
            int rank = 0;
            int xp = Experience;
            for (int i = 1; i < Thresholds.Length; i++)
            {
                if (xp < Thresholds[i]) break;
                rank = i;
            }
            return rank;
        }
    }

    public static string RankName => RankNames[RankIndex];
    public static string NextRankName => RankIndex >= RankNames.Length - 1 ? "MAX RANK" : RankNames[RankIndex + 1];
    public static int CurrentRankFloor => Thresholds[RankIndex];
    public static int NextRankThreshold => RankIndex >= Thresholds.Length - 1 ? Thresholds[Thresholds.Length - 1] : Thresholds[RankIndex + 1];
    public static int ExperienceIntoRank => Experience - CurrentRankFloor;
    public static int ExperienceNeededForRank => Mathf.Max(0, NextRankThreshold - CurrentRankFloor);
    public static int ExperienceRemaining => Mathf.Max(0, NextRankThreshold - Experience);
    public static float RankProgress => ExperienceNeededForRank <= 0 ? 1f : Mathf.Clamp01(ExperienceIntoRank / (float)ExperienceNeededForRank);

    public static void RegisterKill()
    {
        PlayerPrefs.SetInt("PW.TotalKills", TotalKills + 1);
        AddExperience(25);
    }

    public static void AddExperience(int amount)
    {
        if (amount <= 0) return;
        PlayerPrefs.SetInt("PW.RankXP", Mathf.Max(0, Experience + amount));
        PlayerPrefs.Save();
    }

    public static void AddExperienceOnce(string rewardKey, int amount)
    {
        if (string.IsNullOrEmpty(rewardKey) || amount <= 0 ||
            PlayerPrefs.GetInt(rewardKey, 0) != 0)
            return;
        PlayerPrefs.SetInt(rewardKey, 1);
        PlayerPrefs.SetInt("PW.RankXP", Mathf.Max(0, Experience + amount));
        PlayerPrefs.Save();
    }

    public static void RecordMatch(bool won, int score, int kills)
    {
        PlayerPrefs.SetInt("PW.MatchesPlayed", MatchesPlayed + 1);
        if (won) PlayerPrefs.SetInt("PW.MatchesWon", MatchesWon + 1);
        int resultBonus = won ? 120 : 35;
        int performanceBonus = Mathf.Clamp(Mathf.Max(0, score) / 5, 0, 500);
        PlayerPrefs.SetInt("PW.RankXP", Mathf.Max(0, Experience + resultBonus + performanceBonus));
        PlayerPrefs.Save();
    }
}
