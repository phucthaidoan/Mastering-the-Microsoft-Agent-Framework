// Copyright (c) Microsoft. All rights reserved.

// This sample demonstrates a Group Chat Orchestration where three specialist agents
// — Designer, Engineer, and Product Manager — critique a feature proposal in
// round-robin order. Each agent speaks once (MaximumIterationCount = 3).
// The workflow streams tokens live to the console as each agent responds.

using MasteringAgentFramework.Shared;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using System.Text.Json;

EnvLoader.LoadRepoRootEnv();

IChatClient chatClient = AgentClientFactory.CreateChatClient();

// ── Feature proposal that kicks off the critique session ──────────────────────
const string featureProposal = """
    Proposed feature: Add a one-click "Export to PDF" button to the user
    dashboard. The button should capture all visible widgets in the current
    layout, preserve colors and fonts, and produce a single-page PDF that
    users can download immediately without leaving the page.

    Please critique this feature from your area of expertise.
    """;

// ── Specialist agents ─────────────────────────────────────────────────────────
AIAgent designer = chatClient.AsAIAgent(
    instructions: """
        You are the UX Designer on the product team.
        Evaluate the proposed feature from a design and usability perspective only.
        Cover layout impact, accessibility, and visual consistency.
        Keep your response concise and grounded in the proposal.
        """,
    name: "Designer");

AIAgent engineer = chatClient.AsAIAgent(
    instructions: """
        You are the Senior Engineer on the product team.
        Evaluate the proposed feature from a technical implementation perspective only.
        Cover feasibility, browser compatibility, performance, and edge cases.
        Keep your response concise and grounded in the proposal.
        """,
    name: "Engineer");

AIAgent productManager = chatClient.AsAIAgent(
    instructions: """
        You are the Product Manager on the product team.
        Evaluate the proposed feature from a product strategy perspective only.
        Cover user value, scope, priority trade-offs, and success metrics.
        Keep your response concise and grounded in the proposal.
        """,
    name: "ProductManager");

// ── Build the Group Chat workflow ─────────────────────────────────────────────
// RoundRobinGroupChatManager cycles through agents in declaration order.
// MaximumIterationCount = 3 → Designer → Engineer → ProductManager → stop.
Workflow workflow = AgentWorkflowBuilder
    .CreateGroupChatBuilderWith(agents =>
        new RoundRobinGroupChatManager(agents) { MaximumIterationCount = 3 })
    .AddParticipants([designer, engineer, productManager])
    .Build();

// Display the workflow topology as a Mermaid diagram (dev aid)
Console.ForegroundColor = ConsoleColor.DarkGray;
Console.WriteLine("=== Workflow Topology (Mermaid) ===");
Console.WriteLine(workflow.ToMermaidString());
Console.ResetColor();
Console.WriteLine();

// ── Feature proposal header ───────────────────────────────────────────────────
Console.WriteLine("===== Feature Proposal =====");
Console.WriteLine(featureProposal);
Console.WriteLine();

// ── Run with streaming so each agent's tokens appear live ─────────────────────
Console.WriteLine("===== Design Critique Session =====");
Console.WriteLine();

List<ChatMessage> messages = [new(ChatRole.User, featureProposal)];
await RunGroupChatAsync(workflow, messages);

Console.WriteLine();
Console.WriteLine("===== Session complete =====");

// ── Streaming run loop (same pattern as Orchestration.Sequential/Concurrent) ──
static async Task RunGroupChatAsync(Workflow workflow, List<ChatMessage> messages)
{
    string? lastExecutorId = null;

    await using StreamingRun run = await InProcessExecution.RunStreamingAsync(workflow, messages);
    await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

    await foreach (WorkflowEvent evt in run.WatchStreamAsync())
    {
        if (evt is AgentResponseUpdateEvent e)
        {
            // Print a header the first time we hear from a new executor
            if (e.ExecutorId != lastExecutorId)
            {
                if (lastExecutorId is not null)
                {
                    Console.WriteLine();   // blank line between speakers
                }

                lastExecutorId = e.ExecutorId;
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"--- {e.ExecutorId} ---");
                Console.ResetColor();
            }

            Console.Write(e.Update.Text);

            // Surface any tool calls (defensive — these agents use no tools)
            if (e.Update.Contents.OfType<FunctionCallContent>().FirstOrDefault()
                    is FunctionCallContent call)
            {
                Console.WriteLine();
                Console.WriteLine(
                    $"  [Calling '{call.Name}': {JsonSerializer.Serialize(call.Arguments)}]");
            }
        }
        else if (evt is WorkflowOutputEvent)
        {
            // Group chat is done; the output is the full conversation history.
            Console.WriteLine();
            break;
        }
        else if (evt is WorkflowErrorEvent workflowError)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine(
                workflowError.Exception?.ToString() ?? "Unknown workflow error.");
            Console.ResetColor();
        }
        else if (evt is ExecutorFailedEvent executorFailed)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine(
                $"Executor '{executorFailed.ExecutorId}' failed: " +
                $"{executorFailed.Data?.ToString() ?? "unknown error"}");
            Console.ResetColor();
        }
    }
}
