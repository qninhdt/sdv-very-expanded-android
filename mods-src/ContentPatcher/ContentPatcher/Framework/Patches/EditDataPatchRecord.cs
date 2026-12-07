using ContentPatcher.Framework.Tokens;
using ContentPatcher.Framework.Tokens.Json;
using Pathoschild.Stardew.Common.Utilities;

namespace ContentPatcher.Framework.Patches;

/// <summary>An entry in a data file to change.</summary>
internal class EditDataPatchRecord : IContextual
{
    /*********
    ** Fields
    *********/
    private static readonly IContextualState EmptyState = new ContextualState();

    /// <summary>The underlying contextual values (null when neither key nor value contains tokens).</summary>
    private readonly AggregateContextual? Contextuals;


    /*********
    ** Accessors
    *********/
    /// <summary>The unique key for the entry in the data file.</summary>
    public ITokenString Key { get; }

    /// <summary>The entry value to set.</summary>
    public TokenizableJToken? Value { get; }

    /// <summary>Whether either the key or value contains tokens.</summary>
    public bool HasTokens => this.Contextuals != null;

    /// <inheritdoc />
    public bool IsMutable => this.Contextuals?.IsMutable ?? false;

    /// <inheritdoc />
    public bool IsReady => this.Contextuals?.IsReady ?? true;


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="key">The unique key for the entry in the data file.</param>
    /// <param name="value">The entry value to set.</param>
    public EditDataPatchRecord(IManagedTokenString key, TokenizableJToken? value)
    {
        this.Key = key;
        this.Value = value;

        if (key.HasAnyTokens || value?.HasTokens == true)
        {
            this.Contextuals = new AggregateContextual()
                .Add(key)
                .Add(value);
        }
    }

    /// <inheritdoc />
    public bool UpdateContext(IContext context)
    {
        return this.Contextuals?.UpdateContext(context) ?? false;
    }

    /// <inheritdoc />
    public IInvariantSet GetTokensUsed()
    {
        return this.Contextuals?.GetTokensUsed() ?? InvariantSets.Empty;
    }

    /// <inheritdoc />
    public IContextualState GetDiagnosticState()
    {
        return this.Contextuals?.GetDiagnosticState() ?? EditDataPatchRecord.EmptyState;
    }
}
