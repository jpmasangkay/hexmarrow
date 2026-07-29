using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

public class SetupPlayerAnimator : MonoBehaviour
{
    [MenuItem("Tools/Setup Player Animator")]
    public static void DoSetup()
    {
        GameObject player = Selection.activeGameObject;
        if (player == null)
        {
            Debug.LogError("Please select your Player object in the Hierarchy first!");
            return;
        }

        Animator animator = player.GetComponent<Animator>();
        if (animator == null)
        {
            animator = player.AddComponent<Animator>();
        }

        string path = "Assets/PlayerAnimator.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        // Add Parameters
        AddParameter(controller, "Speed", AnimatorControllerParameterType.Float);
        AddParameter(controller, "Horizontal", AnimatorControllerParameterType.Float);
        AddParameter(controller, "Vertical", AnimatorControllerParameterType.Float);

        // Get Root State Machine
        AnimatorStateMachine rootStateMachine = controller.layers[0].stateMachine;

        // Check if states exist, if not create them
        AnimatorState idleState = GetOrCreateState(rootStateMachine, "Idle");
        AnimatorState moveState = GetOrCreateState(rootStateMachine, "Move");

        // Add Transitions if they don't exist
        if (idleState.transitions.Length == 0)
        {
            AnimatorStateTransition toMove = idleState.AddTransition(moveState);
            toMove.AddCondition(AnimatorConditionMode.Greater, 0.01f, "Speed");
            toMove.hasExitTime = false;
            toMove.duration = 0;
        }

        if (moveState.transitions.Length == 0)
        {
            AnimatorStateTransition toIdle = moveState.AddTransition(idleState);
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.01f, "Speed");
            toIdle.hasExitTime = false;
            toIdle.duration = 0;
        }

        animator.runtimeAnimatorController = controller;
        Debug.Log("Player Animator Controller created/updated at " + path + " and assigned to " + player.name + ". You can now assign your animation clips to the Idle and Move states.");
    }

    private static void AddParameter(AnimatorController controller, string name, AnimatorControllerParameterType type)
    {
        foreach (var param in controller.parameters)
        {
            if (param.name == name) return;
        }
        controller.AddParameter(name, type);
    }

    private static AnimatorState GetOrCreateState(AnimatorStateMachine sm, string name)
    {
        foreach (var childState in sm.states)
        {
            if (childState.state.name == name)
            {
                return childState.state;
            }
        }
        return sm.AddState(name);
    }
}
