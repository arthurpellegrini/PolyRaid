using UnityEngine;
using UnityEngine.InputSystem;

namespace InputSystem
{
    public class PlayerInputController : MonoBehaviour
    {
        [Header("Player Input Values")]
        public Vector2 move;
        public Vector2 look;
        public bool jump;
        public bool sprint;
        public bool shoot;
        public bool reload;

        // Polled tactical FPS states
        public bool shootHeld;
        public bool shootPressedThisFrame;
        public bool aimHeld;
        public bool reloadPressedThisFrame;
        public bool crouchActive;
        public bool grenadePressedThisFrame;
        public int weaponSwitchRequest; // 0 = none, 1 = M4, 2 = M19, -1 = toggle

        private bool _crouchToggled;

        public void OnMove(InputValue value) { MoveInput(value.Get<Vector2>()); }
        public void MoveInput(Vector2 newMoveDirection) { move = newMoveDirection; }

        public void OnLook(InputValue value) { LookInput(value.Get<Vector2>()); }
        public void LookInput(Vector2 newLookDirection) { look = newLookDirection; }

        public void OnJump(InputValue value) { JumpInput(value.isPressed); }
        public void JumpInput(bool newJumpState)
        {
            jump = newJumpState;
            if (newJumpState) _crouchToggled = false;
        }

        public void OnSprint(InputValue value) { SprintInput(value.isPressed); }
        public void SprintInput(bool newSprintState) { sprint = newSprintState; }

        public void OnShoot(InputValue value) { ShootInput(value.isPressed); }
        public void ShootInput(bool newShootState) { shoot = newShootState; }

        public void OnReload(InputValue value) { ReloadInput(value.isPressed); }
        public void ReloadInput(bool newReloadState) { reload = newReloadState; }

        public void PollCombatInputs(bool allowGameplayInput)
        {
            weaponSwitchRequest = 0;
            shootPressedThisFrame = false;
            reloadPressedThisFrame = false;
            grenadePressedThisFrame = false;

            if (!allowGameplayInput)
            {
                move = Vector2.zero;
                look = Vector2.zero;
                jump = false;
                sprint = false;
                shoot = false;
                shootHeld = false;
                aimHeld = false;
                reload = false;
                return;
            }

            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            if (mouse != null)
            {
                shootHeld = mouse.leftButton.isPressed;
                shootPressedThisFrame = mouse.leftButton.wasPressedThisFrame || shoot;
                aimHeld = mouse.rightButton.isPressed;

                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.05f)
                {
                    weaponSwitchRequest = -1;
                }

                if (mouse.middleButton.wasPressedThisFrame)
                {
                    grenadePressedThisFrame = true;
                }
            }
            else
            {
                shootHeld = shoot;
                shootPressedThisFrame = shoot;
                aimHeld = false;
            }

            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame || reload)
                {
                    reloadPressedThisFrame = true;
                }

                if (kb.cKey.wasPressedThisFrame)
                {
                    _crouchToggled = !_crouchToggled;
                }

                crouchActive = _crouchToggled || kb.leftCtrlKey.isPressed;
                if (sprint && move.sqrMagnitude > 0.01f)
                {
                    _crouchToggled = false;
                    crouchActive = kb.leftCtrlKey.isPressed;
                }

                if (kb.gKey.wasPressedThisFrame)
                {
                    grenadePressedThisFrame = true;
                }

                if (kb.digit1Key.wasPressedThisFrame) weaponSwitchRequest = 1;
                else if (kb.digit2Key.wasPressedThisFrame) weaponSwitchRequest = 2;
                else if (kb.qKey.wasPressedThisFrame) weaponSwitchRequest = -1;
            }

            shoot = false;
            reload = false;
        }

        public void ResetTransientInputs()
        {
            _crouchToggled = false;
            crouchActive = false;
            jump = false;
            shoot = false;
            shootHeld = false;
            aimHeld = false;
            reload = false;
        }
    }
}
