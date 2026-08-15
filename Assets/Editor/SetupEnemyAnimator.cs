using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

/// <summary>
/// Creates the EnemyAnimator controller at Assets/Animations/Enemy/EnemyAnimator.controller
/// with all required parameters (Speed, Horizontal, Vertical floats + Die, Hit triggers),
/// then assigns it to every Enemy component found in the active scene.
///
/// Run via: Tools ▶ Setup Enemy Animator (All Enemies In Scene)
/// </summary>
public static class SetupEnemyAnimator
{
    private const string ControllerPath = "Assets/Animations/Enemy/EnemyAnimator.controller";

    [MenuItem("Tools/Setup Enemy Animator (All Enemies In Scene)")]
    public static void Run()
    {
        // ── 1. Create or load the controller ──────────────────────────────────
        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

        if (ctrl == null)
        {
            ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            Debug.Log($"[SetupEnemyAnimator] Created new controller at {ControllerPath}");
        }
        else
        {
            Debug.Log($"[SetupEnemyAnimator] Updating existing controller at {ControllerPath}");
        }

        // ── 2. Ensure all required parameters exist ───────────────────────────
        EnsureParam(ctrl, "Speed",      AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Horizontal", AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Vertical",   AnimatorControllerParameterType.Float);
        EnsureParam(ctrl, "Die",        AnimatorControllerParameterType.Trigger);
        EnsureParam(ctrl, "Hit",        AnimatorControllerParameterType.Trigger);

        // ── 3. Build state machine (Idle ↔ Move, AnyState → Hit/Die) ─────────
        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState idle = GetOrCreateState(sm, "Idle");
        AnimatorState move = GetOrCreateState(sm, "Move");
        AnimatorState hit  = GetOrCreateState(sm, "Hit");
        AnimatorState die  = GetOrCreateState(sm, "Die");

        sm.defaultState = idle;

        // Position states visually
        sm.states[FindStateIndex(sm, "Idle")].position = new Vector3(200,   0, 0);
        sm.states[FindStateIndex(sm, "Move")].position = new Vector3(200, 100, 0);
        sm.states[FindStateIndex(sm, "Hit") ].position = new Vector3(450,   0, 0);
        sm.states[FindStateIndex(sm, "Die") ].position = new Vector3(450, 100, 0);

        // Idle → Move  (Speed > 0.01)
        if (idle.transitions.Length == 0)
        {
            var t = idle.AddTransition(move);
            t.AddCondition(AnimatorConditionMode.Greater, 0.01f, "Speed");
            t.hasExitTime = false;
            t.duration = 0;
        }

        // Move → Idle  (Speed < 0.01)
        if (move.transitions.Length == 0)
        {
            var t = move.AddTransition(idle);
            t.AddCondition(AnimatorConditionMode.Less, 0.01f, "Speed");
            t.hasExitTime = false;
            t.duration = 0;
        }

        // Hit → Idle   (exit after 90% of clip)
        if (hit.transitions.Length == 0)
        {
            var t = hit.AddTransition(idle);
            t.hasExitTime = true;
            t.exitTime = 0.9f;
            t.duration = 0;
        }

        // AnyState → Hit  (Hit trigger)
        EnsureAnyStateTransition(sm, hit, "Hit");

        // AnyState → Die  (Die trigger)
        EnsureAnyStateTransition(sm, die, "Die");

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();

        // ── 4. Assign to every Enemy in the active scene ─────────────────────
        Enemy[] enemies = Object.FindObjectsByType<Enemy>(FindObjectsInactive.Include);
        int assigned = 0;

        foreach (Enemy enemy in enemies)
        {
            Animator anim = enemy.GetComponent<Animator>();
            if (anim == null) continue;

            Undo.RecordObject(anim, "Assign EnemyAnimator");
            anim.runtimeAnimatorController = ctrl;
            EditorUtility.SetDirty(anim);
            assigned++;
        }

        // Mark scene dirty so the change is saved
        if (assigned > 0)
            UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();

        Debug.Log($"[SetupEnemyAnimator] Done — controller saved, assigned to {assigned} enemy/enemies in scene.");
        EditorUtility.DisplayDialog(
            "Enemy Animator Setup Complete",
            $"EnemyAnimator.controller created/updated with all required parameters.\n\n" +
            $"Assigned to {assigned} Enemy object(s) in the active scene.\n\n" +
            $"Save the scene (Ctrl+S) to persist.",
            "OK");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static void EnsureParam(AnimatorController ctrl, string name,
                                    AnimatorControllerParameterType type)
    {
        foreach (var p in ctrl.parameters)
            if (p.name == name) return;
        ctrl.AddParameter(name, type);
    }

    private static AnimatorState GetOrCreateState(AnimatorStateMachine sm, string name)
    {
        foreach (var cs in sm.states)
            if (cs.state.name == name) return cs.state;
        return sm.AddState(name);
    }

    private static int FindStateIndex(AnimatorStateMachine sm, string name)
    {
        for (int i = 0; i < sm.states.Length; i++)
            if (sm.states[i].state.name == name) return i;
        return 0;
    }

    private static void EnsureAnyStateTransition(AnimatorStateMachine sm,
                                                  AnimatorState dst, string triggerName)
    {
        foreach (var t in sm.anyStateTransitions)
            if (t.destinationState == dst) return;

        var tr = sm.AddAnyStateTransition(dst);
        tr.AddCondition(AnimatorConditionMode.If, 0, triggerName);
        tr.hasExitTime = false;
        tr.duration = 0;
        tr.canTransitionToSelf = false;
    }
}
