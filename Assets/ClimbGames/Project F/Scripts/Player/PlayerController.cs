using ClimbGames.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace ClimbGames.ProjectF
{
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private NavMeshAgent player;
        [SerializeField] private float moveSpeed = 5f;

        private VariableJoystick joystick;

        async void Start()
        {
            Transform parent = UIManager.Instance.transform.FindChildByName("HUD");
            joystick = await AssetManager.InstantiateAsync<VariableJoystick>("PlayerJoystick", parent);
            // 만드는 사이 씬이 바뀌었으면 남기지 않음
            if (this == null && joystick != null)
                Destroy(joystick.gameObject);
        }

        // 조이스틱은 씬이 바뀌어도 남는 UI 아래에 있으므로 함께 없앰
        void OnDestroy()
        {
            if (joystick != null)
                Destroy(joystick.gameObject);
        }

        void Update()
        {
            if (joystick == null)
                return;

            Vector3 direction = new Vector3(joystick.Horizontal, 0, joystick.Vertical);

            if (direction.sqrMagnitude > 0.01f)
            {
                // 캐릭터 회전
                player.transform.rotation = Quaternion.LookRotation(direction);

                // NavMesh 위에서 부드럽게 이동
                player.Move(direction * moveSpeed * Time.deltaTime);
            }

            //if (Keyboard.current.IsPressed())
        }
    }
}