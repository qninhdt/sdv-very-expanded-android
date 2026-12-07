using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Newtonsoft.Json.Linq;
using Pathoschild.Stardew.Common.Utilities;

namespace ContentPatcher.Framework.Tokens.Json;

/// <summary>A JSON structure containing tokenizable values.</summary>
internal class TokenizableJToken : IContextual
{
    /*********
    ** Fields
    *********/
    private static readonly IContextualState EmptyState = new ContextualState();

    /// <summary>The underlying contextual values (null when there are no tokenized proxy fields).</summary>
    private readonly AggregateContextual? Contextuals;


    /*********
    ** Accessors
    *********/
    /// <summary>The underlying JSON structure.</summary>
    public JToken Value { get; }

    /// <summary>Whether this JSON structure contains any tokenizable fields.</summary>
    public bool HasTokens => this.Contextuals != null;

    /// <inheritdoc />
    public bool IsMutable => this.Contextuals?.IsMutable ?? false;

    /// <inheritdoc />
    public bool IsReady => this.Contextuals?.IsReady ?? true;

    /// <summary>Whether the tokenizable token represents a string value, instead of an object or array.</summary>
    [MemberNotNullWhen(true, nameof(TokenizableJToken.Value))]
    public bool IsString => this.Value is JValue;


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="value">The JSON object to modify.</param>
    /// <param name="proxyFields">The tokenizable fields which can be updated to change tokens in the JSON structure.</param>
    public TokenizableJToken(JToken value, IEnumerable<TokenizableProxy> proxyFields)
    {
        this.Value = value;
        if (proxyFields is TokenizableProxy[] arr)
        {
            if (arr.Length > 0)
                this.Contextuals = new AggregateContextual().Add(arr);
        }
        else if (proxyFields != null)
        {
            var agg = new AggregateContextual().Add(proxyFields);
            if (agg.Values is ICollection<IContextual> col ? col.Count > 0 : HasAnyElement(agg.Values))
                this.Contextuals = agg;
        }
    }

    private static bool HasAnyElement(IEnumerable<IContextual> values)
    {
        using var e = values.GetEnumerator();
        return e.MoveNext();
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
        return this.Contextuals?.GetDiagnosticState() ?? TokenizableJToken.EmptyState;
    }

    /// <summary>Get the token strings contained in the JSON structure.</summary>
    public IEnumerable<IManagedTokenString> GetTokenStrings()
    {
        if (this.Contextuals == null)
            yield break;

        foreach (IContextual contextual in this.Contextuals.Values)
        {
            if (contextual is IManagedTokenString tokenStr)
                yield return tokenStr;
            if (contextual is TokenizableProxy proxy)
                yield return proxy.TokenString;
        }
    }
}
