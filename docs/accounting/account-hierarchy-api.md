# Account hierarchy API

## Read the account tree

Returns the explicit parent-child hierarchy stored for a financial book.

- **Method:** `GET`
- **Route:** `/api/financial-books/{financialBookId}/accounts/tree`
- **Permission:** `Accounts.Read`
- **Authentication:** Bearer JWT

The endpoint returns only accounts belonging to the requested financial book. The caller must be its owner or an active member with the required permission.

### Successful response — 200

```json
{
  "financialBookId": "11111111-1111-1111-1111-111111111111",
  "roots": [
    {
      "id": "22222222-2222-2222-2222-222222222222",
      "parentAccountId": null,
      "code": "1000",
      "name": "Cash",
      "type": "Asset",
      "status": "Active",
      "level": 0,
      "children": [
        {
          "id": "33333333-3333-3333-3333-333333333333",
          "parentAccountId": "22222222-2222-2222-2222-222222222222",
          "code": "1001",
          "name": "Bank",
          "type": "Asset",
          "status": "Active",
          "level": 1,
          "children": []
        }
      ]
    }
  ]
}
```

The names and identifiers above are illustrative. Actual `type` and `status` values are the corresponding domain enum names.

### Response rules

- `roots` contains accounts whose `parentAccountId` is null.
- `children` contains direct children only; each child can contain its own `children`.
- `level` is zero-based: roots are level 0, their children level 1, and so on.
- Roots and siblings are ordered by account code, case-insensitively, with account ID as a deterministic tie-breaker.
- An empty financial book returns `roots: []`.
- Parentage comes only from the persisted `ParentAccountId`; account-code prefixes are never used to infer relationships.
- This is a read-only endpoint. It does not modify accounts or posting permissions.

### Error responses

| HTTP status | Meaning |
|---|---|
| 400 | Invalid request, including an empty financial-book identifier |
| 401 | Authentication is missing or invalid |
| 403 | The caller is authenticated but lacks the required permission |
| 404 | The financial book does not exist or is not accessible to the caller |
| 500 | The stored hierarchy is inconsistent, such as a missing parent or a cycle |

Errors handled by the API use the standard Problem Details response shape and include a `traceId`.

## Related operations

- Change an account's parent: `PUT /api/financial-books/{financialBookId}/accounts/{accountId}/parent`
- Send `parentAccountId: null` to remove an account's parent.
