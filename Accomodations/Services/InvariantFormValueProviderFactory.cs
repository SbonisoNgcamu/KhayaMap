using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Accomodations.Services;

// HTML number/date inputs submit invariant values, regardless of the Windows host's regional settings.
public sealed class InvariantFormValueProviderFactory : IValueProviderFactory
{
    public async Task CreateValueProviderAsync(ValueProviderFactoryContext context)
    {
        var request = context.ActionContext.HttpContext.Request;
        if (request.HasFormContentType)
            context.ValueProviders.Add(new FormValueProvider(BindingSource.Form,
                await request.ReadFormAsync(context.ActionContext.HttpContext.RequestAborted), CultureInfo.InvariantCulture));
    }
}
