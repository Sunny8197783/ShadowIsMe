using UnityEngine;
using UnityEngine.InputSystem;

namespace EncoreOfShadows.Combat
{
    public enum CombatButton
    {
        Attack = 0,
        Dash = 1,
        Guard = 2,
        Rewind = 3,
    }

    /// <summary>컨트롤러가 입력 장치를 모르게 하는 계약입니다. 테스트와 AI도 이 계약으로 조작합니다.</summary>
    public interface ICombatInput
    {
        Vector2 Move { get; }
        bool GuardHeld { get; }

        /// <summary>버퍼에 남은 입력이 있으면 꺼내고 true를 돌려줍니다.</summary>
        bool TryConsume(CombatButton button);

        /// <summary>마우스로 조준 중이면 화면 좌표를 돌려줍니다. 패드라면 false입니다.</summary>
        bool TryGetPointer(out Vector2 screenPosition);
    }

    /// <summary>
    /// Input System 입력을 읽어 짧게 버퍼링합니다. 버퍼는 게임 시간으로 재므로
    /// 히트스톱 중에 누른 버튼도 사라지지 않습니다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputReader : MonoBehaviour, ICombatInput
    {
        private const int BUTTON_COUNT = 4;

        [Header("입력 버퍼")]
        [Tooltip("버튼을 미리 눌러도 인정하는 시간(초)")]
        [SerializeField, Range(0f, 0.5f)] private float _bufferSeconds = 0.18f;

        [Header("키 설정 (비워 두면 기본 키)")]
        [SerializeField] private InputAction _move = new InputAction("Move", InputActionType.Value);
        [SerializeField] private InputAction _attack = new InputAction("Attack", InputActionType.Button);
        [SerializeField] private InputAction _dash = new InputAction("Dash", InputActionType.Button);
        [SerializeField] private InputAction _guard = new InputAction("Guard", InputActionType.Button);
        [SerializeField] private InputAction _rewind = new InputAction("Rewind", InputActionType.Button);

        private readonly float[] _pressedAt = new float[BUTTON_COUNT];
        private bool _usingGamepad;

        public Vector2 Move { get; private set; }
        public bool GuardHeld { get; private set; }

        private void Awake()
        {
            AddDefaultBindings();
            ClearBuffer();
        }

        private void OnEnable()
        {
            _move.Enable();
            _attack.Enable();
            _dash.Enable();
            _guard.Enable();
            _rewind.Enable();
        }

        private void OnDisable()
        {
            _move.Disable();
            _attack.Disable();
            _dash.Disable();
            _guard.Disable();
            _rewind.Disable();
            Move = Vector2.zero;
            GuardHeld = false;
            ClearBuffer();
        }

        private void Update()
        {
            Move = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            GuardHeld = _guard.IsPressed();
            Buffer(_attack, CombatButton.Attack);
            Buffer(_dash, CombatButton.Dash);
            Buffer(_guard, CombatButton.Guard);
            Buffer(_rewind, CombatButton.Rewind);
        }

        public bool TryConsume(CombatButton button)
        {
            int index = (int)button;
            if (Time.time - _pressedAt[index] > _bufferSeconds)
            {
                return false;
            }

            _pressedAt[index] = float.NegativeInfinity;
            return true;
        }

        public bool TryGetPointer(out Vector2 screenPosition)
        {
            Mouse mouse = Mouse.current;
            if (_usingGamepad || mouse == null)
            {
                screenPosition = default;
                return false;
            }

            screenPosition = mouse.position.ReadValue();
            return true;
        }

        private void Buffer(InputAction action, CombatButton button)
        {
            if (!action.WasPressedThisFrame())
            {
                return;
            }

            _pressedAt[(int)button] = Time.time;
            _usingGamepad = action.activeControl != null && action.activeControl.device is Gamepad;
        }

        private void ClearBuffer()
        {
            for (int i = 0; i < _pressedAt.Length; i++)
            {
                _pressedAt[i] = float.NegativeInfinity;
            }
        }

        private void AddDefaultBindings()
        {
            if (_move.bindings.Count == 0)
            {
                _move.AddCompositeBinding("2DVector")
                    .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                    .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
                _move.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone");
            }

            AddIfEmpty(_attack, "<Mouse>/leftButton", "<Gamepad>/buttonWest");
            AddIfEmpty(_dash, "<Keyboard>/space", "<Gamepad>/buttonSouth");
            AddIfEmpty(_guard, "<Mouse>/rightButton", "<Gamepad>/leftShoulder");
            AddIfEmpty(_rewind, "<Keyboard>/r", "<Gamepad>/buttonNorth");
        }

        private static void AddIfEmpty(InputAction action, string keyboardMouse, string gamepad)
        {
            if (action.bindings.Count > 0)
            {
                return;
            }

            action.AddBinding(keyboardMouse);
            action.AddBinding(gamepad);
        }
    }
}
