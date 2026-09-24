using UnityEngine;

public class OrcWalkingState : IOrcState
{
    private OrcFSM orc;

    public OrcWalkingState(OrcFSM orc)
    {
        this.orc = orc;
    }

    public void Enter()
    {
        if (orc.animator) orc.animator.CrossFade("Walking", 0.1f);
    }

    public void Update()
    {
        if (orc.player == null)
        {
            orc.ChangeState(orc.IdleState);
            return;
        }

        float distance = Vector3.Distance(orc.transform.position, orc.player.position);

        if (distance > orc.detectionRange * 1.2f)
        {
            orc.ChangeState(orc.IdleState);
            return;
        }

        if (distance <= orc.attackRange)
        {
            orc.ChangeState(orc.AttackState);
            return;
        }

        // Поворот и движение в сторону игрока
        Vector3 direction = (orc.player.position - orc.transform.position).normalized;
        direction.y = 0;

        if (direction != Vector3.zero)
        {
            Quaternion lookRotation = Quaternion.LookRotation(direction);
            orc.transform.rotation = Quaternion.Slerp(orc.transform.rotation, lookRotation, Time.deltaTime * 5f);
        }

        orc.transform.position += direction * orc.moveSpeed * Time.deltaTime;
    }

    public void Exit() { }
}