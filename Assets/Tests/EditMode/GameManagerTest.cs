using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// EditMode: scene-changing paths are intentionally excluded from Run All.
[Category("GameplayRegression")]
public class GameManagerTests
{
    private readonly List<GameObject> owned = new List<GameObject>();
    private GameManager gameManager;

    [SetUp]
    public void SetUp()
    {
        AnomalyManager.ResetRun();
        gameManager = Own(new GameObject("TGCoverage_GameManager")).AddComponent<GameManager>();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject obj in owned)
            if (obj != null) Object.DestroyImmediate(obj);
        owned.Clear();
        AnomalyManager.ResetRun();
    }

    [Test]
    public void InitialState_IsExploring()
    {
        Assert.AreEqual(GameManager.GameState.Exploring, gameManager.CurrentState);
    }

    

    [TestCase(GameManager.GameState.Exploring)]
    [TestCase(GameManager.GameState.Paused)]
    public void SafeStateChange_UpdatesStateAndNotifiesSubscriber(GameManager.GameState desired)
    {
        if (desired == GameManager.GameState.Exploring)
        {
            gameManager.ChangeState(GameManager.GameState.Paused);
        }

        List<GameManager.GameState> notifications = Listen();

        gameManager.ChangeState(desired);

        Assert.AreEqual(desired, gameManager.CurrentState);
        CollectionAssert.AreEqual(new[] { desired }, notifications);
    }

    [Test]
    public void DuplicateStateChanges_DoNotGenerateNotifications()
    {
        List<GameManager.GameState> notifications = Listen();

        gameManager.ChangeState(GameManager.GameState.Exploring);

        Assert.IsEmpty(notifications);

        gameManager.ChangeState(GameManager.GameState.Paused);
        gameManager.ChangeState(GameManager.GameState.Paused);

        Assert.AreEqual(
            GameManager.GameState.Paused,
            gameManager.CurrentState);

        CollectionAssert.AreEqual(
            new[] { GameManager.GameState.Paused },
            notifications);
    }



    [Test]
    public void MultipleStateChanges_NotifySubscribersInOrder()
    {
        List<GameManager.GameState> notifications = Listen();
        gameManager.ChangeState(GameManager.GameState.Paused);
        gameManager.ChangeState(GameManager.GameState.Exploring);
        CollectionAssert.AreEqual(
            new[] { GameManager.GameState.Paused, GameManager.GameState.Exploring },
            notifications);
        Assert.AreEqual(GameManager.GameState.Exploring, gameManager.CurrentState);
    }

    [Test]
    public void UnsubscribedListener_ReceivesNoFurtherNotifications()
    {
        int received = 0;
        System.Action<GameManager.GameState> listener = _ => received++;
        gameManager.OnStateChanged += listener;
        gameManager.ChangeState(GameManager.GameState.Paused);
        gameManager.OnStateChanged -= listener;
        gameManager.ChangeState(GameManager.GameState.Exploring);
        Assert.AreEqual(1, received);
    }

    [Test]
    public void VictoryState_NotifiesAndRemainsVictory()
    {
        List<GameManager.GameState> notifications = Listen();
        LogAssert.Expect(LogType.Log, "You Win!");
        gameManager.ChangeState(GameManager.GameState.Victory);
        Assert.AreEqual(GameManager.GameState.Victory, gameManager.CurrentState);
        CollectionAssert.AreEqual(new[] { GameManager.GameState.Victory }, notifications);
    }

    [Test]
    public void FailureState_NotifiesAndDoesNotImmediatelyReload()
    {
        List<GameManager.GameState> notifications = Listen();
        LogAssert.Expect(LogType.Log, "Level failed - retrying same anomaly after Retry.");
        gameManager.ChangeState(GameManager.GameState.Failure);
        Assert.AreEqual(GameManager.GameState.Failure, gameManager.CurrentState);
        CollectionAssert.AreEqual(new[] { GameManager.GameState.Failure }, notifications);
    }

    [Test]
    public void DoorSelected_IncorrectDoor_EntersFailure()
    {
        List<GameManager.GameState> notifications = Listen();
        LogAssert.Expect(LogType.Log, "No-anomaly door selected - incorrect choice.");
        LogAssert.Expect(LogType.Log, "Level failed - retrying same anomaly after Retry.");
        gameManager.DoorSelected(DoorType.NoAnomaly);
        Assert.AreEqual(GameManager.GameState.Failure, gameManager.CurrentState);
        CollectionAssert.AreEqual(new[] { GameManager.GameState.Failure }, notifications);
    }

    [Test]
    public void FailedDoor_WithActiveAnomaly_DoesNotAwardCompletion()
    {
        AnomalyManager anomalyManager = MakeAnomalyManager();
        anomalyManager.anomalies = new[] { Own(new GameObject("TGCoverage_ActivePrefab")) };
        SetCurrentAnomalyIndex(anomalyManager, 0);
        InjectAnomalyManager(anomalyManager);

        LogAssert.Expect(LogType.Log, "No-anomaly door selected - incorrect choice.");
        LogAssert.Expect(LogType.Log, "Level failed - retrying same anomaly after Retry.");
        gameManager.DoorSelected(DoorType.NoAnomaly);

        Assert.AreEqual(GameManager.GameState.Failure, gameManager.CurrentState);
        Assert.AreEqual(0, anomalyManager.GetCompletedAnomalyCount());
        Assert.AreEqual(0, anomalyManager.CurrentAnomalyIndex,
            "A failed choice must not clear the pending anomaly.");
    }

    [Test]
    public void DoorSelected_UnknownDoor_DoesNotChangeStateOrNotify()
    {
        List<GameManager.GameState> notifications = Listen();
        gameManager.DoorSelected((DoorType)(-1));
        Assert.AreEqual(GameManager.GameState.Exploring, gameManager.CurrentState);
        Assert.IsEmpty(notifications);
    }

    [Test]
    public void Progression_MissingAnomalyManager_ReportsErrorButDoesNotAwardProgress()
    {
        List<GameManager.GameState> notifications = Listen();
        LogAssert.Expect(LogType.Error, "GameManager: No active anomaly to complete.");
        gameManager.ChangeState(GameManager.GameState.Progression);
        Assert.AreEqual(GameManager.GameState.Progression, gameManager.CurrentState);
        CollectionAssert.AreEqual(new[] { GameManager.GameState.Progression }, notifications);
    }

    [Test]
    public void Progression_WithManagerButNoActiveAnomaly_ReportsError()
    {
        AnomalyManager anomalyManager = MakeAnomalyManager();
        InjectAnomalyManager(anomalyManager);
        List<GameManager.GameState> notifications = Listen();
        LogAssert.Expect(LogType.Error, "GameManager: No active anomaly to complete.");
        gameManager.ChangeState(GameManager.GameState.Progression);
        Assert.AreEqual(0, anomalyManager.GetCompletedAnomalyCount());
        Assert.AreEqual(GameManager.GameState.Progression, gameManager.CurrentState);
        CollectionAssert.AreEqual(new[] { GameManager.GameState.Progression }, notifications);
    }

    [Test]
    public void DoorSelected_AnomalyDoor_WaitsForPlayerToIdentifyAnomaly()
    {
        LogAssert.Expect(LogType.Log, "Anomaly door selected - opening anomaly menu.");
        gameManager.DoorSelected(DoorType.Anomaly);
        Assert.AreEqual(GameManager.GameState.ChoosingAnomaly, gameManager.CurrentState);
    }

    // ---- Sprint 6: correct anomaly identification triggers the win condition ----

    [Test]
    public void CorrectAnomaly_TriggersVictory()
    {
        MakeReportableAnomalyManager();
        List<GameManager.GameState> notifications = Listen();

        LogAssert.Expect(LogType.Log, "Correct anomaly selected: Chase");
        LogAssert.Expect(LogType.Log, "You Win!");
        gameManager.DoorSelected(DoorType.Anomaly);
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.Chase);

        Assert.AreEqual(GameManager.GameState.Victory, gameManager.CurrentState);
        Assert.IsTrue(gameManager.HasWon);
        CollectionAssert.AreEqual(
            new[] { GameManager.GameState.ChoosingAnomaly, GameManager.GameState.Victory },
            notifications);
    }

    [Test]
    public void SubmitAnomalyAnswer_WhileExploring_IsIgnored()
    {
        MakeReportableAnomalyManager();
        List<GameManager.GameState> notifications = Listen();

        gameManager.SubmitAnomalyAnswer(
            AnomalyManager.AnomalyCategory.Chase);

        Assert.AreEqual(
            GameManager.GameState.Exploring,
            gameManager.CurrentState);

        Assert.IsFalse(gameManager.HasWon);
        Assert.IsEmpty(notifications);
    }

    [Test]
    public void SubmitAnomalyAnswer_AfterFailure_IsIgnored()
    {
        MakeReportableAnomalyManager();

        gameManager.DoorSelected(DoorType.NoAnomaly);

        Assert.AreEqual(
            GameManager.GameState.Failure,
            gameManager.CurrentState);

        List<GameManager.GameState> notifications = Listen();

        gameManager.SubmitAnomalyAnswer(
            AnomalyManager.AnomalyCategory.Chase);

        Assert.AreEqual(
            GameManager.GameState.Failure,
            gameManager.CurrentState);

        Assert.IsFalse(gameManager.HasWon);
        Assert.IsEmpty(notifications);
    }

    [Test]
    public void CorrectAnomaly_WithUnusedAnomaliesLeft_DoesNotLoadNextLevel()
    {
        // Two prefabs: under the old flow this would have entered Progression
        // and reloaded the scene for the next anomaly.
        MakeReportableAnomalyManager();
        string sceneBefore = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        List<GameManager.GameState> notifications = Listen();

        gameManager.DoorSelected(DoorType.Anomaly);
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.Chase);

        CollectionAssert.DoesNotContain(notifications, GameManager.GameState.Progression);
        Assert.AreEqual(sceneBefore,
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
        Assert.AreEqual(GameManager.GameState.Victory, gameManager.CurrentState);
    }

    [Test]
    public void WrongAnomaly_StillFailsAndKeepsSameAnomalyForRetry()
    {
        AnomalyManager anomalyManager = MakeReportableAnomalyManager();
        List<GameManager.GameState> notifications = Listen();

        LogAssert.Expect(LogType.Log, "Level failed - retrying same anomaly after Retry.");
        gameManager.DoorSelected(DoorType.Anomaly);
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.SpookyElements);

        Assert.AreEqual(GameManager.GameState.Failure, gameManager.CurrentState);
        Assert.IsFalse(gameManager.HasWon);
        Assert.AreEqual(0, anomalyManager.GetCompletedAnomalyCount());
        Assert.AreEqual(0, anomalyManager.CurrentAnomalyIndex,
            "A wrong answer must not clear the pending anomaly.");
        CollectionAssert.AreEqual(
            new[] { GameManager.GameState.ChoosingAnomaly, GameManager.GameState.Failure },
            notifications);
    }

    [Test]
    public void RepeatedInteractions_TriggerVictoryOnlyOnce()
    {
        MakeReportableAnomalyManager();
        List<GameManager.GameState> notifications = Listen();

        gameManager.DoorSelected(DoorType.Anomaly);
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.Chase);

        // Repeated clicks, more door triggers, and even a forced re-open
        // of the report menu must not award the win again.
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.Chase);
        gameManager.DoorSelected(DoorType.Anomaly);
        gameManager.DoorSelected(DoorType.NoAnomaly);
        gameManager.ChangeState(GameManager.GameState.ChoosingAnomaly);
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.Chase);

        int victories = notifications.FindAll(s => s == GameManager.GameState.Victory).Count;
        Assert.AreEqual(1, victories);
        Assert.IsTrue(gameManager.HasWon);
    }

    [Test]
    public void Win_ResetsRunProgress_SoRestartBeginsFresh()
    {
        MakeReportableAnomalyManager();
        gameManager.DoorSelected(DoorType.Anomaly);
        gameManager.SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory.Chase);

        // Static run data must not carry the solved anomaly into the next session.
        Assert.AreEqual(-1, GetStaticInt("activeAnomalyIndex"));
        Assert.AreEqual(-1, GetStaticInt("activeSpawnIndex"));

        // A restart reloads the scene, which creates a fresh GameManager.
        GameManager restarted = Own(new GameObject("TGCoverage_RestartedGameManager"))
            .AddComponent<GameManager>();
        Assert.AreEqual(GameManager.GameState.Exploring, restarted.CurrentState);
        Assert.IsFalse(restarted.HasWon);
        Assert.AreEqual(0, MakeAnomalyManager().GetCompletedAnomalyCount());
    }

    [Test]
    public void ExistingProgressionState_StillCompletesAnomalyWhenEnteredDirectly()
    {
        // Level progression code is unchanged; only the correct-answer path no
        // longer routes through it. Entering it with the last anomaly still wins.
        AnomalyManager anomalyManager = MakeAnomalyManager();
        anomalyManager.anomalies = new[] { Own(new GameObject("TGCoverage_SolePrefab")) };
        InjectAnomalyManager(anomalyManager);
        SetCurrentAnomalyIndex(anomalyManager, 0);

        LogAssert.Expect(LogType.Log, "You Win!");
        gameManager.ChangeState(GameManager.GameState.Progression);

        Assert.AreEqual(1, anomalyManager.GetCompletedAnomalyCount());
        Assert.AreEqual(GameManager.GameState.Victory, gameManager.CurrentState);
    }

    // Two anomaly prefabs (Chase, SpookyElements) with index 0 (Chase) active.
    private AnomalyManager MakeReportableAnomalyManager()
    {
        AnomalyManager manager = MakeAnomalyManager();
        manager.anomalies = new[]
        {
            Own(new GameObject("TGCoverage_ChasePrefab")),
            Own(new GameObject("TGCoverage_SpookyPrefab"))
        };
        typeof(AnomalyManager)
            .GetField("anomalyCategories", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(manager, new[]
            {
                AnomalyManager.AnomalyCategory.Chase,
                AnomalyManager.AnomalyCategory.SpookyElements
            });
        InjectAnomalyManager(manager);
        SetCurrentAnomalyIndex(manager, 0);
        return manager;
    }

    private static int GetStaticInt(string fieldName)
    {
        FieldInfo field = typeof(AnomalyManager).GetField(
            fieldName, BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(field, "Missing static AnomalyManager." + fieldName);
        return (int)field.GetValue(null);
    }

    [Test]
    public void RetryLevel_WithoutFailureState_DoesNotChangeState()
    {
        gameManager.ChangeState(GameManager.GameState.Paused);
        gameManager.RetryLevel();
        Assert.AreEqual(GameManager.GameState.Paused, gameManager.CurrentState);
    }

    [Test]
    public void RetryLevel_AfterVictory_DoesNotOverrideWinState()
    {
        LogAssert.Expect(LogType.Log, "You Win!");
        gameManager.ChangeState(GameManager.GameState.Victory);
        gameManager.RetryLevel();
        Assert.AreEqual(GameManager.GameState.Victory, gameManager.CurrentState);
    }

    // Desired hardening: a door event must not reverse an already final state.
    // Currently the manager accepts a new door event after Victory.
    [Test, Explicit("Known gap: DoorSelected accepts inputs after game over.")]
    [Category("KnownGap")]
    public void DoorSelected_AfterVictory_ShouldNotEnterFailure()
    {
        LogAssert.Expect(LogType.Log, "You Win!");
        gameManager.ChangeState(GameManager.GameState.Victory);
        gameManager.DoorSelected(DoorType.NoAnomaly);
        Assert.AreEqual(GameManager.GameState.Victory, gameManager.CurrentState,
            "Further door selections must be ignored after victory.");
    }

    private AnomalyManager MakeAnomalyManager()
    {
        AnomalyManager manager = Own(new GameObject("TGCoverage_AnomalyManager"))
            .AddComponent<AnomalyManager>();
        manager.anomalies = new GameObject[0];
        manager.spawnPoints = new Transform[0];
        return manager;
    }

    private void InjectAnomalyManager(AnomalyManager manager)
    {
        FieldInfo field = typeof(GameManager).GetField(
            "anomalyManager", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, "Missing serialized GameManager.anomalyManager field.");
        field.SetValue(gameManager, manager);
    }

    private static void SetCurrentAnomalyIndex(AnomalyManager manager, int index)
    {
        PropertyInfo property = typeof(AnomalyManager).GetProperty("CurrentAnomalyIndex");
        Assert.IsNotNull(property);
        MethodInfo setter = property.GetSetMethod(true);
        Assert.IsNotNull(setter);
        setter.Invoke(manager, new object[] { index });
    }

    private List<GameManager.GameState> Listen()
    {
        var states = new List<GameManager.GameState>();
        gameManager.OnStateChanged += state => states.Add(state);
        return states;
    }

    private GameObject Own(GameObject obj)
    {
        owned.Add(obj);
        return obj;
    }
}

