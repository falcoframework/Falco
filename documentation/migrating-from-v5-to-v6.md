# Migrating from v5.x to v6.x

The objective of Falco v6.x is to continue to simplify the API and improve the overall development experience long term. The idea being to provide only what is necessary, or what provides the most value in the most frequently developed areas.

## Target framework

Falco v6 targets `net10.0`. Applications targeting .NET 8 or .NET 9 must migrate to .NET 10 before upgrading to Falco v6. Applications targeting .NET 11 can consume the `net10.0` Falco asset.

## Form size limits

Falco v6 applies a default maximum form-content size of 32 MB (`Multipart.DefaultMaxSize`) when using `Request.getForm` or `Request.mapForm`. The limit applies to the aggregate content of multipart fields and uploaded files, rather than independently to each file. URL-encoded form bodies are also buffered and checked against the configured limit.

Use `Request.getFormOptions` or `Request.mapFormOptions` to provide a different limit. If the limit is exceeded, `getForm` returns `None` and `mapForm` invokes its invalid handler.

The `HttpRequest.StreamFormAsync` optional parameter is still named `maxFileSize` for API compatibility, but it now represents the aggregate multipart form-content limit.

## `Request.getFormSecure`

<table>
<tr>
<td>

```fsharp
// Falco v5.x
let myHandler : HttpHandler = fun ctx ->
    task {
        let! form = Request.getFormSecure ctx

        match form with
        | Some form -> // do something with form
        | None -> // handle failed csrf validation
    }
```

</td>
<td>

```fsharp
// Falco v6.x
let myHandler : HttpHandler = fun ctx ->
    task {
        let! form = Request.getForm ctx

        match form with
        | Some form -> // do something with form
        | None -> // handle failed CSRF validation or an oversized form
    }
```

</td>
</tr>
</table>

## `Request.mapFormSecure`


<table>
<tr>
<td>

```fsharp
// Falco v5.x
type MyForm =
    { Name : string }

let myHandler : HttpHandler =
    let formMap (form : FormData) : MyForm  =
        // do something with form

    let handler (myForm : MyForm) : HttpHandler =
        // do something with myForm

    let handleInvalid : HttpHandler =
        // handle failed csrf validation

    Request.mapFormSecure formMap handler handleInvalid
```

</td>
<td>

```fsharp
// Falco v6.x
type MyForm =
    { Name : string }

let myHandler : HttpHandler =
    let formMap (form : FormData) : MyForm  =
        // do something with form

    let handler (myForm : MyForm) : HttpHandler =
        // do something with myForm

    let handleInvalid : HttpHandler =
        // handle failed CSRF validation or an oversized form

    Request.mapForm formMap handler handleInvalid
```

</td>
</tr>
</table>
