using TShockAPI;
using TShockAPI.Commanding;
using UnifierTSL.Commanding;
using UnifierTSL.Commanding.Endpoints;

namespace ProgressBag;

public static class ExecCommand
{
    // Follow UTSL's player command dispatch, including the legacy fallback.
    // Configured commands never replace the caller's group.
    public static bool HandleCommand(this TSPlayer player, string text)
    {
        if (!player.RealPlayer || player.GetCurrentServer() is not { } world || string.IsNullOrWhiteSpace(text))
            return false;
        if (!text.StartsWith(Commands.Specifier, StringComparison.Ordinal)
            && !text.StartsWith(Commands.SilentSpecifier, StringComparison.Ordinal))
            text = Commands.Specifier + text;

        var executor = new CommandExecutor(world, checked((byte)player.Index));
        var request = new CommandDispatchRequest
        {
            EndpointId = new CommandEndpointId("tshock-player"),
            ExecutionContext = new TSExecutionContext(executor, true, new CommandInvocationTarget("player")),
            RawInput = text,
            CommandPrefixes = [Commands.Specifier, Commands.SilentSpecifier]
        };
        var result = CommandDispatchCoordinator.DispatchAsync(request).GetAwaiter().GetResult();
        if (result.Matched) return result.Handled && result.Outcome?.Succeeded != false;
        return Commands.RequiresLegacyDispatch(executor, result.ExecutionRequest?.InvokedRoot)
            && Commands.HandleCommand(executor, text);
    }
}
