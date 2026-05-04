using UnityEngine;

public class FirstPersonController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float jumpForce = 5f;

    [Header("Look")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float mouseSensitivity = 2f;
    [SerializeField] private float maxPitchAngle = 80f;
    [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 0.7f, 0f);

    [Header("Ground Check")]
    [SerializeField] private float capsuleRadius = 0.3f;
    [SerializeField] private float groundCheckDist = 0.1f;
    [SerializeField] private Transform playerObject;

    private Rigidbody rb;
    private CapsuleCollider col;
    private float pitch = 0f;
    private float yaw = 0f;
    private bool isGrounded;
    
    Builder builder;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<CapsuleCollider>();

        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.freezeRotation = true;

        playerCamera.transform.SetParent(null);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        yaw = transform.eulerAngles.y;
        
        builder = GetComponent<Builder>();
    }

    void Update()
    {
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        yaw += mouseX;
        pitch -= mouseY;
        pitch = Mathf.Clamp(pitch, -maxPitchAngle, maxPitchAngle);

        // Rotate player body immediately in Update
        playerObject.rotation = Quaternion.Euler(0f, yaw, 0f);

        if (Input.GetButtonDown("Jump") && isGrounded)
            rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);

        playerCamera.transform.position = transform.position + cameraOffset;
        playerCamera.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        
        if(Input.GetKeyDown(KeyCode.B))
        {
            builder.OnSwitchMode();
            builder.isInBuildMode = !builder.isInBuildMode;
            
        }
    }

    void FixedUpdate()
    {
        CheckGrounded();
        HandleMovement();
    }

    void HandleMovement()
    {
        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");

        Vector3 move = (playerObject.right * h + playerObject.forward * v).normalized;

        rb.linearVelocity = new Vector3(
            move.x * moveSpeed,
            rb.linearVelocity.y,
            move.z * moveSpeed
        );
    }

    void CheckGrounded()
    {
        float halfHeight = col.height * 0.5f - capsuleRadius;
        Vector3 bottom = transform.position + col.center - Vector3.up * halfHeight;
        Vector3 top = transform.position + col.center + Vector3.up * halfHeight;

        isGrounded = Physics.CapsuleCast(
            top,
            bottom,
            capsuleRadius,
            Vector3.down,
            groundCheckDist
        );
    }
}