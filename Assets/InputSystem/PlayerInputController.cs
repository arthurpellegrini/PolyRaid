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

        // Polled frame-accurate FPS states
        public bool shootHeld;
        public bool shootPressedThisFrame;
        public bool aimHeld;
        public bool reloadPressedThisFrame;
        public bool crouchActive;
        public bool grenadePressedThisFrame;
        public int weaponSwitchRequest; // 0 = none, 1 = M4, 2 = M19, -1 = toggle
        public int killstreakRequest;   // 0 = none, -1 = best available [V], 1 = UAV [3], 2 = Sentry [4], 3 = AirStrike [5]

        private bool _crouchToggled;
        private float _jumpBufferUntil;

        private void Awake()
        {
            GameSettings.EnsureLoaded();
            if (UnityEngine.InputSystem.InputSystem.settings != null &&
                UnityEngine.InputSystem.InputSystem.settings.updateMode != InputSettings.UpdateMode.ProcessEventsInDynamicUpdate)
            {
                UnityEngine.InputSystem.InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            }
        }

        // Legacy SendMessages callbacks kept as no-op so PlayerInput component never throws
        public void OnMove(InputValue value) { }
        public void MoveInput(Vector2 newMoveDirection) { move = newMoveDirection; }
        public void OnLook(InputValue value) { }
        public void LookInput(Vector2 newLookDirection) { look = newLookDirection; }
        public void OnJump(InputValue value) { }
        public void JumpInput(bool newJumpState) { jump = newJumpState; }
        public void OnSprint(InputValue value) { }
        public void SprintInput(bool newSprintState) { sprint = newSprintState; }
        public void OnShoot(InputValue value) { }
        public void ShootInput(bool newShootState) { shoot = newShootState; }
        public void OnReload(InputValue value) { }
        public void ReloadInput(bool newReloadState) { reload = newReloadState; }

        public void PollCombatInputs(bool allowGameplayInput)
        {
            weaponSwitchRequest = 0;
            killstreakRequest = 0;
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
                _jumpBufferUntil = 0f;
                return;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;

            // 1. Raw, un-inverted, un-scaled Mouse Delta (+X = right, +Y = up on desk)
            Vector2 rawLook = Vector2.zero;
            if (mouse != null)
            {
                rawLook = mouse.delta.ReadValue();
                shootHeld = mouse.leftButton.isPressed;
                shootPressedThisFrame = mouse.leftButton.wasPressedThisFrame;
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

            if (pad != null)
            {
                Vector2 stickLook = pad.rightStick.ReadValue();
                if (stickLook.sqrMagnitude > 0.02f)
                {
                    rawLook += stickLook * (1400f * Time.deltaTime);
                }
                if (pad.rightTrigger.isPressed) shootHeld = true;
                if (pad.rightTrigger.wasPressedThisFrame) shootPressedThisFrame = true;
                if (pad.leftTrigger.isPressed) aimHeld = true;
            }
            look = rawLook;

            // 2. Customizable keyboard bindings (via GameSettings) + Arrow keys secondary support
            Vector2 rawMove = Vector2.zero;
            if (kb != null)
            {
                if (GameSettings.IsActionHeld(kb, BindableAction.MoveRight) || kb.rightArrowKey.isPressed) rawMove.x += 1f;
                if (GameSettings.IsActionHeld(kb, BindableAction.MoveLeft) || kb.leftArrowKey.isPressed) rawMove.x -= 1f;
                if (GameSettings.IsActionHeld(kb, BindableAction.MoveForward) || kb.upArrowKey.isPressed) rawMove.y += 1f;
                if (GameSettings.IsActionHeld(kb, BindableAction.MoveBackward) || kb.downArrowKey.isPressed) rawMove.y -= 1f;

                sprint = GameSettings.IsActionHeld(kb, BindableAction.Sprint);

                if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.Jump))
                {
                    _jumpBufferUntil = Time.time + 0.14f;
                    _crouchToggled = false;
                }

                if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.Reload))
                {
                    reloadPressedThisFrame = true;
                }

                if (GameSettings.CrouchToggleMode)
                {
                    if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.Crouch))
                    {
                        _crouchToggled = !_crouchToggled;
                    }
                    crouchActive = _crouchToggled || kb.leftCtrlKey.isPressed;
                }
                else
                {
                    _crouchToggled = false;
                    crouchActive = GameSettings.IsActionHeld(kb, BindableAction.Crouch) || kb.leftCtrlKey.isPressed;
                }

                if (sprint && rawMove.sqrMagnitude > 0.01f)
                {
                    _crouchToggled = false;
                    if (GameSettings.CrouchToggleMode)
                    {
                        crouchActive = kb.leftCtrlKey.isPressed;
                    }
                }

                if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.Grenade))
                {
                    grenadePressedThisFrame = true;
                }

                if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.Weapon1)) weaponSwitchRequest = 1;
                else if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.Weapon2)) weaponSwitchRequest = 2;

                if (GameSettings.WasActionPressedThisFrame(kb, BindableAction.ActivateKillstreak)) killstreakRequest = -1;
                else if (kb.digit3Key.wasPressedThisFrame) killstreakRequest = 1;
                else if (kb.digit4Key.wasPressedThisFrame) killstreakRequest = 2;
                else if (kb.digit5Key.wasPressedThisFrame) killstreakRequest = 3;
            }

            if (pad != null)
            {
                Vector2 stickMove = pad.leftStick.ReadValue();
                if (stickMove.sqrMagnitude > rawMove.sqrMagnitude) rawMove = stickMove;
                if (pad.buttonSouth.wasPressedThisFrame) _jumpBufferUntil = Time.time + 0.14f;
                if (pad.buttonWest.wasPressedThisFrame) reloadPressedThisFrame = true;
                if (pad.leftStickButton.isPressed) sprint = true;
            }

            move = rawMove.sqrMagnitude > 1f ? rawMove.normalized : rawMove;
            jump = Time.time <= _jumpBufferUntil;
        }

        public void ConsumeJump()
        {
            _jumpBufferUntil = 0f;
            jump = false;
        }

        public void ResetTransientInputs()
        {
            _crouchToggled = false;
            _jumpBufferUntil = 0f;
            crouchActive = false;
            jump = false;
            shoot = false;
            shootHeld = false;
            aimHeld = false;
            reload = false;
            move = Vector2.zero;
            look = Vector2.zero;
        }
    }
}
