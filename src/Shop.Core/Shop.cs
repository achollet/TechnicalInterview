using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;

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

    public void UpdateQuantity(int productId, int quantity)
    {
        var item = _items.FirstOrDefault(i => i.Product.Id == productId);
        if (item != null)
        {
            item.Quantity = quantity;
        }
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
    private readonly Dictionary<int, int> _reservedByProductId = new();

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

    public bool ReserveStock(int productId, int quantity)
    {
        var stock = GetStockAsync(productId).Result;
        _reservedByProductId.TryGetValue(productId, out var reserved);

        if (stock - reserved >= quantity)
        {
            if (_reservedByProductId.ContainsKey(productId))
            {
                _reservedByProductId[productId] = _reservedByProductId[productId] + quantity;
            }
            else
            {
                _reservedByProductId.Add(productId, quantity);
            }

            return true;
        }

        return false;
    }
}

public enum DiscountType
{
    Percentage,
    FixedAmount
}

public class Discount
{
    public string Code { get; set; } = "";
    public DiscountType Type { get; set; }
    public double Value { get; set; }
    public double MinimumTotal { get; set; }
    public DateTime ExpiresAt { get; set; }
}

public class DiscountEngine
{
    public List<Discount> ActiveDiscounts { get; } = new();

    public void RegisterDiscount(Discount discount)
    {
        ActiveDiscounts.Add(discount);
    }

    public Discount? ValidateCode(string code)
    {
        try
        {
            Discount? found = null;
            for (var i = 0; i < ActiveDiscounts.Count; i++)
            {
                if (ActiveDiscounts[i].Code.ToUpper() == code.ToUpper())
                {
                    if (ActiveDiscounts[i].ExpiresAt > DateTime.Now)
                    {
                        found = ActiveDiscounts[i];
                    }
                }
            }

            if (found == null)
            {
                throw new Exception("Invalid discount code: " + code);
            }

            return found;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public double CalculateBestDiscount(Cart cart, IEnumerable<string> codes)
    {
        double best = 0;
        if (cart != null)
        {
            if (codes != null)
            {
                foreach (var code in codes)
                {
                    foreach (var discount in ActiveDiscounts)
                    {
                        if (discount.Code == code)
                        {
                            if (discount.ExpiresAt > DateTime.Now)
                            {
                                double tmp = 0;
                                foreach (var item in cart.Items)
                                {
                                    tmp = tmp + (double)item.Product.UnitPrice * item.Quantity;
                                }

                                if (tmp >= discount.MinimumTotal)
                                {
                                    double amount;
                                    if (discount.Type == DiscountType.Percentage)
                                    {
                                        amount = tmp * discount.Value / 100;
                                    }
                                    else
                                    {
                                        amount = discount.Value;
                                    }

                                    if (amount > best)
                                    {
                                        best = amount;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        return Math.Truncate(best * 100) / 100;
    }
}

public class Order
{
    public Guid Id { get; } = Guid.NewGuid();
    public int CustomerId { get; set; }
    public string CustomerEmail { get; set; } = "";
    public List<CartItem> Lines { get; } = new();
    public double Total { get; set; }
    public double ShippingCost { get; set; }
    public bool IsPaid { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public void ApplyDiscount(double amount)
    {
        Total = Total - amount;
    }
}

public class CheckoutService
{
    private readonly InventoryService _inventory;
    private readonly DiscountEngine _discounts;

    public CheckoutService(InventoryService inventory, DiscountEngine discounts)
    {
        _inventory = inventory;
        _discounts = discounts;
    }

    public Order Checkout(Cart cart, Customer customer, string? discountCode)
    {
        var email = customer.Email.ToUpper();

        foreach (var item in cart.Items)
        {
            var stock = _inventory.GetStockAsync(item.Product.Id).Result;
            if (stock < item.Quantity)
            {
                throw new Exception("Not enough stock for " + item.Product.Name);
            }

            _inventory.ReserveStock(item.Product.Id, item.Quantity);
        }

        double tmp = 0;
        foreach (var item in cart.Items)
        {
            tmp = tmp + (double)item.Product.UnitPrice * item.Quantity;
        }

        var order = new Order
        {
            CustomerId = cart.CustomerId,
            CustomerEmail = email,
            Total = tmp
        };
        order.Lines.AddRange(cart.Items);

        if (discountCode != null)
        {
            var discount = _discounts.ValidateCode(discountCode);
            if (discount != null)
            {
                var amount = _discounts.CalculateBestDiscount(cart, new[] { discountCode });
                order.ApplyDiscount(amount);
            }
        }

        if (tmp > 100)
        {
            order.ShippingCost = 0;
        }
        else
        {
            order.ShippingCost = 5.9;
        }

        if (cart.Items.Count == 0)
        {
            throw new Exception("Cart is empty");
        }

        return order;
    }

    public void Pay(Order order)
    {
        order.Total = order.Total + order.ShippingCost;
        order.IsPaid = true;
    }
}

public static class OrderHelper
{
    public static string Process(Order order)
    {
        var result = "";
        result = result + "Order " + order.Id + " for customer " + order.CustomerId + "\n";
        foreach (var line in order.Lines)
        {
            result = result + line.Product.Name + " x" + line.Quantity + " = "
                   + (double)line.Product.UnitPrice * line.Quantity + "\n";
        }

        result = result + "Shipping: " + order.ShippingCost + "\n";
        result = result + "Total: " + order.Total;
        return result;
    }
}

public class ShopDbContext : DbContext
{
    public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>().Ignore(o => o.Lines);
    }
}
