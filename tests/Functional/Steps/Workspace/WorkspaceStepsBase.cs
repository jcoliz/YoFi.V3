using YoFi.V3.Tests.Functional.Infrastructure;
using YoFi.V3.Tests.Functional.Pages;

namespace YoFi.V3.Tests.Functional.Steps.Workspace;

/// <summary>
/// Base class for workspace-related step definition classes.
/// </summary>
/// <param name="context">Test context providing access to test infrastructure.</param>
/// <remarks>
/// Provides shared infrastructure for all workspace step classes:
/// - Common helper methods (prefix handling, object store access)
/// - Page object factory methods
/// - Composition of shared step classes
///
/// All workspace step classes should inherit from this base to maintain consistency.
/// Object store keys are centralized in <see cref="ObjectStoreKeys"/>.
/// </remarks>
public abstract class WorkspaceStepsBase(ITestContext context)
{
    /// <summary>
    /// Test context providing access to test infrastructure.
    /// </summary>
    protected readonly ITestContext _context = context;

    #region Composed Step Classes

    protected readonly NavigationSteps NavigationSteps = new(context);
    protected readonly AuthSteps AuthSteps = new(context);

    #endregion

    #region Helper Methods

    /// <summary>
    /// Adds the __TEST__ prefix to a name for test controller API calls.
    /// </summary>
    /// <param name="name">The name without prefix.</param>
    /// <returns>The name with __TEST__ prefix.</returns>
    protected static string AddTestPrefix(string name) => $"__TEST__{name}";

    /// <summary>
    /// Gets the current or newly renamed workspace name from object store.
    /// </summary>
    /// <returns>The workspace name with __TEST__ prefix.</returns>
    /// <remarks>
    /// Checks for KEY_NEW_WORKSPACE_NAME first (after rename), then falls back to KEY_CURRENT_WORKSPACE.
    /// </remarks>
    protected string GetCurrentOrNewWorkspaceName()
    {
        return _context.ObjectStore.Contains<string>(ObjectStoreKeys.NewWorkspaceName)
            ? _context.ObjectStore.Get<string>(ObjectStoreKeys.NewWorkspaceName)!
            : _context.ObjectStore.Get<string>(ObjectStoreKeys.CurrentWorkspace)!;
    }

    /// <summary>
    /// Gets the last transaction payee from object store.
    /// </summary>
    /// <returns>The payee name of the last transaction.</returns>
    protected string GetLastTransactionPayee()
    {
        return _context.ObjectStore.Get<string>(ObjectStoreKeys.TransactionPayee);
    }

    /// <summary>
    /// Asserts that a user cannot perform a specific action.
    /// </summary>
    /// <param name="actionKey">The object store key for the permission check.</param>
    /// <param name="message">The assertion failure message.</param>
    /// <exception cref="InvalidOperationException">Thrown when the permission check key is not found.</exception>
    protected void AssertCannotPerformAction(string actionKey, string message)
    {
        var canPerform = _context.ObjectStore.Get<object>(actionKey) as bool?;
        Assert.That(canPerform, Is.False, message);
    }

    /// <summary>
    /// Gets the current test username (with __TEST__ prefix).
    /// </summary>
    /// <returns>The full username with __TEST__ prefix.</returns>
    /// <remarks>
    /// Uses the canonical Test Control setup identity. This key is set by login and
    /// workspace entitlement setup steps, independently of browser authentication state.
    /// </remarks>
    protected string GetCurrentTestUsername()
    {
        return _context.ObjectStore.Get<string>(ObjectStoreKeys.TestControlUser);
    }

    #endregion
}
