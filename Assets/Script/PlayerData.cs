using System;
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

public class PlayerData : MonoBehaviour
{
    public static PlayerData inst { get; private set; }

    // Survey metadata
    public string SurveyID { get; set; }
    public string UserID { get; set; }

    // Player Info
    public string Name { get; set; }
    public string Email { get; set; }
    public string PhoneNumber { get; set; }
    public string ID { get; set; }

    // Private data not directly serialized
    private int winRandIndex { get; set; }
    private float Winnings { get; set; }
    private float paymentRoundResult; // this player's own result in the payment round: the x of SetNormalizeWinning

    // Called when the script instance is loaded
    private void Awake()
    {
        if (inst == null)
        {
            inst = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // Save the final reward record of this run (PlayerData_<runId>_P<role>; replaces the legacy fixed "PlayerData" key,
    // which every later experiment of the same anonymous player overwrote). Same eight fields and meanings as the legacy
    // record, plus the run identity and the keys of this player's round records.
    // Completion gate: returns true only when (1) this client recorded exactly one round record for each real round 0-5
    // of this run with no conflict, and (2) the final record AND every round record are confirmed by Cloud Save. The
    // final payload is built once (first call) and reused by every retry, so a retry never changes the reward or the
    // payment round; failed round records are retried with their original payloads. A round that was never recorded
    // cannot be repaired by a retry: the gate then fails (ExperimentRun.RoundsComplete is false), while the recorded
    // rounds and the final record are still saved so that the data that exists reaches Cloud Save.
    public async Task<bool> SaveFinalRecordAsync()
    {
        string finalKey = ExperimentRun.FinalKey();
        if (!ExperimentRun.IsValidKey(finalKey))
        {
            Debug.LogError("SAVE: invalid Cloud Save key " + finalKey + " - nothing saved"); // cannot happen with generated run IDs
            return false;
        }
        if (!ResearchSaveQueue.IsRegistered(finalKey))
        {
            ResearchSaveQueue.Register(finalKey, ExperimentRun.ToPayload(ToFinalRecord()));
        }
        var roundKeys = new System.Collections.Generic.List<string>(ExperimentRun.RoundKeys);
        var missing = ExperimentRun.MissingRounds();
        bool roundsComplete = ExperimentRun.RoundsComplete;
        Task<bool> rounds = roundKeys.Count > 0 ? ResearchSaveQueue.EnsureSavedAsync(roundKeys) : Task.FromResult(true);
        Task<bool> final = ResearchSaveQueue.SaveAsync(finalKey);
        bool roundsSaved = await rounds;
        bool finalSaved = await final;
        bool passed = roundsComplete && roundsSaved && finalSaved;
        roundKeys.Add(finalKey);
        string completeness = roundsComplete ? "" : "rounds never recorded: [" + string.Join(",", missing) + "]; conflicts: "
            + ExperimentRun.RoundConflicts.Count + " (" + string.Join(" | ", ExperimentRun.RoundConflicts) + "); ";
        Debug.Log("SAVE: completion gate " + (passed ? "PASSED" : "NOT PASSED") + " - " + completeness
            + ResearchSaveQueue.Describe(roundKeys));
        return passed;
    }

    private FinalRecordModel ToFinalRecord()
    {
        PlayerDataModel m = ToModel();
        return new FinalRecordModel
        {
            SchemaVersion = ExperimentRun.SchemaVersion,
            RunId = ExperimentRun.EnsureRunId(),
            RunIdShared = ExperimentRun.RunIdShared,
            PlayerRole = ExperimentRun.PlayerRole,
            RoomName = ExperimentRun.RoomName,
            SurveyID = m.SurveyID,
            UserID = m.UserID,
            Name = m.Name,
            Email = m.Email,
            PhoneNumber = m.PhoneNumber,
            ID = m.ID,
            WinRandIndex = m.WinRandIndex,
            Winnings = m.Winnings,
            PaymentRoundResult = this.paymentRoundResult,
            Completed = ExperimentRun.RoundsComplete,
            RoundKeys = new System.Collections.Generic.List<string>(ExperimentRun.RoundKeys)
        };
    }

    // Load data from cloud (you'd need to parse JSON back into model)
    public async void LoadData()
    {
        string keyName = "PlayerData";
        DatabaseManager.inst.LoadData(keyName);

        // You can call ApplyJson(...) here after retrieving the JSON string

        string key = "PlayerData";

        // This assumes LoadData returns the JSON string. If not, use a callback.
        string json = await DatabaseManager.inst.LoadData(key); // <-- make sure LoadData returns Task<string>

        if (!string.IsNullOrEmpty(json))
        {
            PlayerData.PlayerDataModel model = JsonConvert.DeserializeObject<PlayerData.PlayerDataModel>(json);

            if (model != null)
            {
                Debug.Log("Loaded Player Data:");
                Debug.Log($"SurveyID: {model.SurveyID}");
                Debug.Log($"UserID: {model.UserID}");
                Debug.Log($"Name: {model.Name}");
                Debug.Log($"Email: {model.Email}");
                Debug.Log($"Phone: {model.PhoneNumber}");
                Debug.Log($"ID: {model.ID}");
                Debug.Log($"Winnings: {model.Winnings}");
                Debug.Log($"Win Round Index: {model.WinRandIndex}");

                // You can also use the model to populate the live PlayerData instance if needed:
                //this.inst?.ApplyJson(json);
            }
            else
            {
                Debug.LogError("Failed to deserialize PlayerDataModel");
            }
        }
        else
        {
            Debug.LogWarning("No data found in the cloud.");
        }
    }

    // Export to file (Binary format)
    public void ExportDatabase(string filename)
    {
        try
        {
            using (FileStream fs = new FileStream(filename, FileMode.Create))
            {
                BinaryFormatter formatter = new BinaryFormatter();
                formatter.Serialize(fs, ToModel());
            }
            Debug.Log("Database exported successfully.");
        }
        catch (Exception ex)
        {
            Debug.LogError($"Error exporting database: {ex.Message}");
        }
    }

    // Import from file
    public static PlayerDataModel ImportDatabase(string filename)
    {
        PlayerDataModel database = null;
        try
        {
            using (FileStream fs = new FileStream(filename, FileMode.Open))
            {
                BinaryFormatter formatter = new BinaryFormatter();
                database = (PlayerDataModel)formatter.Deserialize(fs);
            }
            Debug.Log("Database imported successfully.");
        }
        catch (Exception ex)
        {
            Debug.LogError($"Error importing database: {ex.Message}");
        }
        return database;
    }

    // Set data
    public void SetPlayerData(string name, string email = "", string phoneNumber = "", string id = "")
    {
        Name = name;
        Email = email;
        PhoneNumber = phoneNumber;
        ID = id;
    }

    public void SetNormalizeWinning(float x)
    {
        this.Winnings = 30 + Math.Max(0, (x - 45) * 1.5f);
    }

    public void SetRandIndex(int iRand)
    {
        this.winRandIndex = iRand;
        this.paymentRoundResult = RandArrays.inst ? RandArrays.inst.GetNumber(iRand) : 0;
        this.SetNormalizeWinning(this.paymentRoundResult);
    }

    public int GetRandIndex()
    {
        return this.winRandIndex;
    }

    public float GetNormalizeWinning()
    {
        return this.Winnings;
    }

    // Convert to JSON using internal model
    public string ToJson()
    {
        try
        {
            return JsonConvert.SerializeObject(ToModel(), Formatting.Indented);
        }
        catch (Exception ex)
        {
            Debug.LogError($"Error converting to JSON: {ex.Message}");
            return null;
        }
    }

    // Apply JSON (if needed)
    public void ApplyJson(string json)
    {
        try
        {
            var model = JsonConvert.DeserializeObject<PlayerDataModel>(json);
            LoadFromModel(model);
        }
        catch (Exception ex)
        {
            Debug.LogError($"Error loading from JSON: {ex.Message}");
        }
    }

    // Convert to model
    private PlayerDataModel ToModel()
    {
        return new PlayerDataModel
        {
            // The participant's own identifiers live in Config (capture-once). A copy kept here (set each round) can still
            // be a placeholder when the IDs were only captured later, so Config wins unless this copy is a valid ID.
            SurveyID = Config.IsValidSurveyId(this.SurveyID) || Config.inst == null ? this.SurveyID : Config.inst.surveyID,
            UserID = Config.IsValidSurveyId(this.UserID) || Config.inst == null ? this.UserID : Config.inst.userID,
            Name = this.Name,
            Email = this.Email,
            PhoneNumber = this.PhoneNumber,
            ID = this.ID,
            WinRandIndex = this.winRandIndex,
            Winnings = this.Winnings
        };
    }

    // Load from model
    private void LoadFromModel(PlayerDataModel model)
    {
        SurveyID = model.SurveyID;
        UserID = model.UserID;
        Name = model.Name;
        Email = model.Email;
        PhoneNumber = model.PhoneNumber;
        ID = model.ID;
        winRandIndex = model.WinRandIndex;
        Winnings = model.Winnings;
    }

    // 🧪 Internal data class (used for saving/loading)
    [Serializable]
    public class PlayerDataModel
    {
        public string SurveyID;
        public string UserID;
        public string Name;
        public string Email;
        public string PhoneNumber;
        public string ID;
        public int WinRandIndex;
        public float Winnings;
    }

    // Final reward record (schema 2): run identity + the PlayerDataModel fields unchanged + this player's round keys.
    [Serializable]
    public class FinalRecordModel
    {
        public int SchemaVersion;
        public string RecordType = "final";
        public string RunId;
        public bool RunIdShared;
        public int PlayerRole;
        public string UnityPlayerId = ""; // filled when the record is sent (owner of the record)
        public string RoomName;
        public string SurveyID;
        public string UserID;
        public string Name;
        public string Email;
        public string PhoneNumber;
        public string ID;
        public int WinRandIndex;
        public float Winnings;
        // Added for payment checks (additive; records saved before this change do not have them).
        public float PaymentRoundResult; // this player's result in round WinRandIndex; Winnings = 30 + max(0, (x - 45) * 1.5)
        public bool Completed;           // true only when this player recorded all six real rounds without a conflict
        public System.Collections.Generic.List<string> RoundKeys;
    }
}
