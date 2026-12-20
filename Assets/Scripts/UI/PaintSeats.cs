using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Row of round seats, the game's way of showing "players X/Y": a taken seat is painted with
/// one of the 4 game colors, a free one stays blank. Shared by the room cards, the room-size
/// picker and the waiting room. Wired by RoomsScreenSetup.
/// </summary>
public class PaintSeats : MonoBehaviour
{
    [SerializeField] private Image[] seats;

    /// <summary>Shows <paramref name="total"/> seats, the first <paramref name="taken"/> of them painted.</summary>
    public void Show(int taken, int total)
    {
        for (int i = 0; i < seats.Length; i++)
        {
            seats[i].gameObject.SetActive(i < total);
            seats[i].color = i < taken ? SalpiconTheme.GameColors[i % SalpiconTheme.GameColors.Length] : SalpiconTheme.White;
        }
    }
}
