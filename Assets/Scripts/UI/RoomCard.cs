using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>One open room in the list. The whole card is the button: easier to hit on a phone.</summary>
public class RoomCard : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private TMP_Text hostName;
    [SerializeField] private TMP_Text playerCount;
    [SerializeField] private PaintSeats seats;

    private RoomInfo _room;
    private Action<RoomInfo> _onPicked;

    private void Awake() => button.onClick.AddListener(() => _onPicked?.Invoke(_room));

    public void Bind(RoomInfo room, Action<RoomInfo> onPicked)
    {
        _room = room;
        _onPicked = onPicked;
        hostName.text = room.HostName;
        playerCount.text = $"{room.Players}/{room.MaxPlayers}";
        seats.Show(room.Players, room.MaxPlayers);
    }
}
