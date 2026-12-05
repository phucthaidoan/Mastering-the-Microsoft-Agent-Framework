# Group Chat Orchestration

This project demonstrates a **Group Chat** pattern where three specialist agents
— Designer, Engineer, and Product Manager — critique a feature proposal in
round-robin order using `RoundRobinGroupChatManager`.

Key concepts shown:
- `AgentWorkflowBuilder.CreateGroupChatBuilderWith(...)` to wire up the group chat
- `RoundRobinGroupChatManager` with `MaximumIterationCount` to control rounds
- `InProcessExecution.RunStreamingAsync` with event watching for live token output

Run from the repository root:

    dotnet run --project ./src/Orchestration.GroupChat/Orchestration.GroupChat.csproj
