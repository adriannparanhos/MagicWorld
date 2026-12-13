using System;
using UnityEngine;

namespace MagicWorld.Core
{
    public interface IPlayerInput
    {
        Vector2 MoveInput { get; }
        Vector2 LookInput { get; }

        event Action OnJumpPressed;
        event Action OnDashPressed;
        event Action OnPrimaryCastPressed;
        event Action OnSecondaryCastPressed;
    }
}
