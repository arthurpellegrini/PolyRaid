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

        private bool _crouchToggled;
        private float _jumpBufferUntil;

        private void Awake()
        {
            // Force DynamicUpdate so mouse delta & key presses update every rendered frame (not FixedUpdate 50Hz)
            if (UnityEngine.InputSystem.InputSystem.settings != null &&
                UnityEngine.InputSystem.InputSystem.settings.updateMode != InputSettings.UpdateMode.ProcessEventsInDynamicUpdate)
            {
                UnityEngine.InputSystem.InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            }
        }

        // Legacy SendMessages callbacks kept as no-op / gamepad fallback so PlayerInput component never throws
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

            // 2. Crisp physical scan-code movement (automatically ZQSD on AZERTY and WASD on QWERTY + Arrows)
            Vector2 rawMove = Vector2.zero;
            if (kb != null)
            {
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) rawMove.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) rawMove.x -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) rawMove.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) rawMove.y -= 1f;

                sprint = kb.leftShiftKey.isPressed;

                if (kb.spaceKey.wasPressedThisFrame)
                {
                    _jumpBufferUntil = Time.time + 0.14f;
                    _crouchToggled = false;
                }

                if (kb.rKey.wasPressedThisFrame)
                {
                    reloadPressedThisFrame = true;
                }

                if (kb.cKey.wasPressedThisFrame)
                {
                    _crouchToggled = !_crouchToggled;
                }

                crouchActive = _crouchToggled || kb.leftCtrlKey.isPressed;
                if (sprint && rawMove.sqrMagnitude > 0.01f)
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
