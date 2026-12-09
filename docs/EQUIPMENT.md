# Equipment and Laboratories module

URLs: **`/Equipment`** and **`/Laboratories`** (roles **Admin** and **Organization**).

## Who can do what

| Action | Admin | Organization |
|---|---|---|
| See equipment and labs | All | Only its own labs |
| Add / edit / delete laboratories | Any lab, and choose which organization runs it | Its own labs (new labs are assigned to it) |
| Add / edit / delete equipment | In any lab | Only in its own labs |
| Export CSV | Everything (with current filters) | Its own equipment |

Opening another organization's item by typing its URL returns **404 Not Found**.

## Data model

```
ApplicationUser (Organization) 1 ──< many Laboratory 1 ──< many Equipment >── 1 EquipmentCategory
```

| Entity | Key fields |
|---|---|
| `Laboratory` | Name, Code (unique, upper case), Location, Description, OrganizationId (null = Admin-managed) |
| `EquipmentCategory` | Name (8 categories are created by the migration) |
| `Equipment` | Name, Brand, Model, Category, Laboratory, TotalQuantity, AvailableQuantity, InRepairQuantity, Condition, Location, Description, PhotoPath |

Equipment is counted **by quantity**: "Digital Multimeter, 10 units, 7 available".
`AvailableQuantity` starts equal to `TotalQuantity`. Borrowing lowers it when units are picked up and raises it when they come back fine.
Units that come back damaged go to `InRepairQuantity` (set aside, not lent); units reported missing come off `TotalQuantity`.
So **Total = Available + In repair + borrowed**. See [RETURN-CHECKS.md](RETURN-CHECKS.md).

Laboratories can also be **closed for borrowing**: every week on some days (the lab's Edit page), on school holidays, or on a lab's own dates (**Closed days** on the Laboratories page). See [SHOULD-FEATURES.md](SHOULD-FEATURES.md#closed-days).

## Rules (in `Services/Inventory/EquipmentRules.cs`, unit-tested)

- Quantity: 1 to 10,000. When the total is edited, borrowed and in-repair units stay as they are, and the total can't go below them.
- **In repair** (equipment page): when the units are fixed, **Back on the shelf**; when they can't be fixed, **Write off** (taken off the total). The Equipment list shows "1 in repair" under the stock.
- An equipment name can't repeat inside the same lab (case-insensitive).
- Status: **Out of Service** if Damaged or Under Maintenance, **All Borrowed** at 0 available, **Low Stock** at 20% or less, otherwise **Available**.
- Equipment with borrowed units can't be deleted or moved to another lab. A lab with equipment can't be deleted.

## Photo upload (`Services/Inventory/PhotoRules.cs`)

- JPG, PNG or WEBP, at most 2 MB. Checked in the browser and again on the server.
- The server also checks the file's first bytes, so a renamed non-image file is rejected.
- Saved as `wwwroot/uploads/equipment/<random>.jpg`. The original file name is never used.
  Replacing or deleting an item deletes its old photo. The uploads folder is not committed to Git.

## Course requirements covered

- Full CRUD on `Laboratory` and `Equipment` (two of the four required entities), plus `EquipmentCategory`
- One-to-many relationships: Organization → Laboratories → Equipment, Category → Equipment
- Search, filter (category, lab, condition), sort and pagination on the Equipment list
- Validation: data annotations + server rules + client-side (jQuery unobtrusive) with clear messages
- File upload with type and size validation
- Export to CSV, anti-forgery tokens on every form, role-based `[Authorize]`, thin controllers with services
