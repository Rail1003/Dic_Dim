using UnityEngine;

public class OrcFSM : MonoBehaviour
{
    [Header("Components")]
    public Animator animator;
    public Transform player;

    [Header("Settings")]
    public float detectionRange = 10f;
    public float attackRange = 2f;
    public float moveSpeed = 3.5f;
    public float health = 100f;

    private IOrcState currentState;

    // Ссылки на экземпляр каждого состояния
    public OrcIdleState IdleState { get; private set; }
    public OrcWalkingState WalkingState { get; private set; }
    public OrcAttackState AttackState { get; private set; }
    public OrcDyingState DyingState { get; private set; }

    private void Awake()
    {
        IdleState = new OrcIdleState(this);
        WalkingState = new OrcWalkingState(this);
        AttackState = new OrcAttackState(this);
        DyingState = new OrcDyingState(this);
    }

    private void Start()
    {
        // Если игрок не назначен в инспекторе, ищем по тегу
        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        ChangeState(IdleState);
    }

    private void Update()
    {
        if (currentState != null)
        {
            currentState.Update();
        }
    }

    public void ChangeState(IOrcState newState)
    {
        if (currentState == newState) return;

        if (currentState != null)
        {
            currentState.Exit();
        }

        currentState = newState;
        currentState.Enter();
    }

    public void TakeDamage(float damage)
    {
        if (health <= 0) return;

        health -= damage;
        if (health <= 0)
        {
            ChangeState(DyingState);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}