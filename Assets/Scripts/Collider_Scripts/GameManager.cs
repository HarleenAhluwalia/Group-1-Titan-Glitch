using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    [SerializeField] private AnomalyManager anomalyManager;

    public event Action<GameState> OnStateChanged;

    public enum GameState
    {
        Exploring,
        ChoosingAnomaly,
        Progression,
        Failure,
        Victory,
        Paused
    }

    public GameState CurrentState { get; private set; } = GameState.Exploring;

    // True once the player has correctly identified the anomaly.
    // A new GameManager (scene reload) starts a new session with this cleared.
    public bool HasWon { get; private set; }

    public void ChangeState(GameState newState)
    {
        // Prevent repeated door triggers and duplicate answer submissions.
        if (CurrentState == newState)
            return;

        CurrentState = newState;
        OnStateChanged?.Invoke(newState);

        switch (newState)
        {
            case GameState.Progression:
                EnterProgression();
                break;

            case GameState.Failure:
                EnterFailure();
                break;

            case GameState.Victory:
                EnterVictory();
                break;
        }
    }

    // Called by the existing Door_win_loss trigger script.
    public void DoorSelected(DoorType selectedDoor)
    {
        if (CurrentState != GameState.Exploring)
            return;

        if (selectedDoor == DoorType.Anomaly)
        {
            // Do not complete the floor yet: let the player identify the anomaly.
            Debug.Log("Anomaly door selected - opening anomaly menu.");
            ChangeState(GameState.ChoosingAnomaly);
        }
        else if (selectedDoor == DoorType.NoAnomaly)
        {
            // Current game design always spawns one anomaly per floor.
            Debug.Log("No-anomaly door selected - incorrect choice.");
            ChangeState(GameState.Failure);
        }
    } // Called by one of the anomalyMenu buttons through UIManager.
    public void SubmitAnomalyAnswer(AnomalyManager.AnomalyCategory answer)
    {
        if (HasWon || CurrentState != GameState.ChoosingAnomaly)
            return;

        if (anomalyManager == null)
        {
            Debug.LogError("GameManager: AnomalyManager is not assigned.");
            return;
        }

        if (!anomalyManager.TryGetCurrentAnomalyCategory(out var correctAnswer))
        {
            Debug.LogError("GameManager: Could not determine the current anomaly category.");
            return;
        }

        if (answer == correctAnswer)
        {
            Debug.Log("Correct anomaly selected: " + answer);
            TriggerWin();
        }
        else
        {
            Debug.Log("Wrong anomaly selected: " + answer +
                      ". Correct answer: " + correctAnswer);
            ChangeState(GameState.Failure);
        }
    }

    // Correctly identifying the anomaly ends the game with a win instead of
    // loading the next level. Can only fire once per gameplay session.
    private void TriggerWin()
    {
        if (HasWon)
            return;

        HasWon = true;

        // Clear run progress so Play Again or Main Menu -> Play starts fresh
        // instead of reloading the anomaly that was just solved.
        AnomalyManager.ResetRun();

        // Reuse the existing Victory state: UIManager shows winMenu and freezes time.
        ChangeState(GameState.Victory);
    }

    private void EnterFailure()
    {
        // Do not complete the active anomaly or restart the music.
        // UIManager shows loseMenu; RetryLevel reloads the same anomaly.
        Debug.Log("Level failed - retrying same anomaly after Retry.");
    }

    private void EnterProgression()
    {
        if (anomalyManager == null || anomalyManager.CurrentAnomalyIndex < 0)
        {
            Debug.LogError("GameManager: No active anomaly to complete.");
            return;
        }

        bool allCompleted = anomalyManager.CompleteCurrentAnomaly();
        if (allCompleted)
        {
            ChangeState(GameState.Victory);
            return;
        }

        Debug.Log("Level passed - loading next unused anomaly.");

        // Restore time before the new level loads (the answer menu paused it).
        Time.timeScale = 1f;

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayRandomLevelSong();

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void EnterVictory()
    {
        Debug.Log("You Win!");
        // UIManager displays winMenu. Do not start a new level song.
    }

    public void StartNewGame()
    {
        Time.timeScale = 1f;
        AnomalyManager.ResetRun();

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayRandomLevelSong();

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void RetryLevel()
    {
        if (CurrentState != GameState.Failure)
            return;

        // Static AnomalyManager state intentionally remains unchanged on retry.
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}

