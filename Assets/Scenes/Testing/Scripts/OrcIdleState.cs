using UnityEngine;

public class OrcIdleState : IOrcState
{
    private OrcFSM orc;

    public OrcIdleState(OrcFSM orc)
    {
        this.orc = orc;
    }

    public void Enter()
    {
        if (orc.animator) orc.animator.CrossFade("Idle_Fight", 0.1f);
    }

    public void Update()
    {
        if (orc.player == null) return;

        float distance = Vector3.Distance(orc.transform.position, orc.player.position);
        if (distance <= orc.detectionRange)
        {
            orc.ChangeState(orc.WalkingState);
        }
    }

    public void Exit() { }
}