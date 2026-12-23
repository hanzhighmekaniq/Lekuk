using Lekuk.Core.Daily;

namespace Lekuk.App;

public sealed class MoneyService(Store store)
{
    public MoneyBook Book { get; } = new(store);
    public event Action? Changed;

    public void Change(Action<MoneyBook> change)
    {
        change(Book);
        Changed?.Invoke();
    }
}
