using System.Collections.Concurrent;

namespace Shop.Core;

public class Product
{
    public int Id { get; }
    public string Name { get; }
    public decimal UnitPrice { get; }

    public Product(int id, string name, decimal unitPrice)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Product name is required.", nameof(name));
        if (unitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Unit price cannot be negative.");

        Id = id;
        Name = name;
        UnitPrice = unitPrice;
    }
}

public class Customer
{
    public int Id { get; }
    public string Name { get; }
    public string? Email { get; }

    public Customer(int id, string name, string? email)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Customer name is required.", nameof(name));

        Id = id;
        Name = name;
        Email = email;
    }
}

public class CartItem
{
    public Product Product { get; }
    public int Quantity { get; internal set; }

    internal CartItem(Product product, int quantity)
    {
        Product = product;
        Quantity = quantity;
    }
}

public class Cart
{
    private readonly List<CartItem> _items = new();

    public int CustomerId { get; }
    public IReadOnlyList<CartItem> Items => _items;

    public Cart(int customerId)
    {
        CustomerId = customerId;
    }

    public void AddItem(Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");

        var existing = _items.FirstOrDefault(i => i.Product.Id == product.Id);
        if (existing is null)
        {
            _items.Add(new CartItem(product, quantity));
        }
        else
        {
            existing.Quantity += quantity;
        }
    }

    public void RemoveItem(int productId)
    {
        _items.RemoveAll(i => i.Product.Id == productId);
    }
}

public class CartService
{
    public Cart CreateCart(Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        return new Cart(customer.Id);
    }

    public decimal GetTotal(Cart cart)
    {
        ArgumentNullException.ThrowIfNull(cart);
        return cart.Items.Sum(i => i.Product.UnitPrice * i.Quantity);
    }
}

public class InventoryService
{
    private readonly ConcurrentDictionary<int, int> _stockByProductId = new();

    public void SetStock(int productId, int quantity)
    {
        if (quantity < 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Stock cannot be negative.");

        _stockByProductId[productId] = quantity;
    }

    public Task<int> GetStockAsync(int productId)
    {
        _stockByProductId.TryGetValue(productId, out var stock);
        return Task.FromResult(stock);
    }

    public bool TryTakeStock(int productId, int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");

        while (true)
        {
            if (!_stockByProductId.TryGetValue(productId, out var current) || current < quantity)
                return false;

            if (_stockByProductId.TryUpdate(productId, current - quantity, current))
                return true;
        }
    }
}
