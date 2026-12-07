using ContentPatcher.Framework.Tokens;
using ContentPatcher.Framework.Tokens.Json;
using Pathoschild.Stardew.Common.Utilities;

namespace ContentPatcher.Framework.Patches;

/// <summary>A specific field in a data file to change.</summary>
internal class EditDataPatchField : IContextual
{
    /*********
    ** Fields
    *********/
    private static readonly IContextualState EmptyState = new ContextualState();

    /// <summary>The underlying contextual values (null when none of entryKey, fieldKey, or value contains tokens).</summary>
    private readonly AggregateContextual? Contextuals;


    /*********
    ** Accessors
    *********/
    /// <summary>The unique key for the entry in the data file.</summary>
    public ITokenString EntryKey { get; }

    /// <summary>The field index to change.</summary>
    public ITokenString FieldKey { get; }

    /// <summary>The entry value to set.</summary>
    public TokenizableJToken? Value { get; }

    /// <summary>Whether any key or value in this field edit contains tokens.</summary>
    public bool HasTokens => this.Contextuals != null;

    /// <inheritdoc />
    public bool IsMutable => this.Contextuals?.IsMutable ?? false;

    /// <inheritdoc />
    public bool IsReady => this.Contextuals?.IsReady ?? true;


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="entryKey">The unique key for the entry in the data file.</param>
    /// <param name="fieldKey">The field number to change.</param>
    /// <param name="value">The entry value to set.</param>
    public EditDataPatchField(IManagedTokenString entryKey, IManagedTokenString fieldKey, TokenizableJToken? value)
    {
        this.EntryKey = entryKey;
        this.FieldKey = fieldKey;
        this.Value = value;

        if (entryKey.HasAnyTokens || fieldKey.HasAnyTokens || value?.HasTokens == true)
        {
            this.Contextuals = new AggregateContextual()
                .Add(entryKey)
                .Add(fieldKey)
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
        return this.Contextuals?.GetDiagnosticState() ?? EditDataPatchField.EmptyState;
    }
}
