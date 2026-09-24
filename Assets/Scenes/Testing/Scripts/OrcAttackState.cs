using UnityEngine;

public class OrcAttackState : IOrcState
{
    private OrcFSM orc;
    private float attackCooldown = 1.5f;
    private float lastAttackTime;

    public OrcAttackState(OrcFSM orc)
    {
        this.orc = orc;
    }

    public void Enter()
    {
        if (orc.animator) orc.animator.CrossFade("Attack", 0.1f);
        lastAttackTime = Time.time;
    }

    public void Update()
    {
        if (orc.player == null)
        {
            orc.ChangeState(orc.IdleState);
            return;
        }

        // Поворачиваемся к игроку
        Vector3 direction = (orc.player.position - orc.transform.position).normalized;
        direction.y = 0;
        if (direction != Vector3.zero)
        {
            orc.transform.rotation = Quaternion.Slerp(orc.transform.rotation, Quaternion.LookRotation(direction), Time.deltaTime * 10f);
        }

        float distance = Vector3.Distance(orc.transform.position, orc.player.position);

        if (distance > orc.attackRange)
        {
            orc.ChangeState(orc.WalkingState);
            return;
        }

        // Повторная атака по кулдауну
        if (Time.time >= lastAttackTime + attackCooldown)
        {
            if (orc.animator) orc.animator.CrossFade("Attack", 0.1f);
            lastAttackTime = Time.time;
        }
    }

    public void Exit() { }
}