namespace Falco

open System
open System.IO
open System.Text
open System.Threading
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.WebUtilities
open Microsoft.Extensions.Primitives
open Microsoft.Net.Http.Headers

module Multipart =
    /// The default maximum size, in bytes, allowed for a multipart request.
    [<Literal>]
    let DefaultMaxSize = 32L * 1024L * 1024L // 32mb

    type private MultipartSizeBudget(maxSize : int64) =
        let mutable bytesRead = 0L

        member _.Consume(count : int) =
            let count = int64 count

            if count > maxSize - bytesRead then
                raise (InvalidOperationException $"Form exceeds maximum size of {maxSize} bytes")

            bytesRead <- bytesRead + count

    let private copySectionAsync
        (source : Stream)
        (destination : Stream)
        (budget : MultipartSizeBudget)
        (ct : CancellationToken) =
        task {
            let buffer = Array.zeroCreate 65536
            let mutable shouldRead = true

            while shouldRead do
                let! count = source.ReadAsync(buffer, 0, buffer.Length, ct)

                match count with
                | 0 ->
                    shouldRead <- false
                | n ->
                    budget.Consume n
                    do! destination.WriteAsync(buffer, 0, n, ct)
        }

    type private MultipartSectionData =
        | NoMultipartData
        | FormValueData of key : string * value : string
        | FormFileData of FormFile

    type private MultipartSection with
        /// Attempts to obtain encoding from the content type, defaulting to UTF-8.
        static member private GetEncodingFromContentType(section : MultipartSection) =
            match MediaTypeHeaderValue.TryParse(StringSegment(section.ContentType)) with
            | false, _     -> System.Text.Encoding.UTF8
            | true, parsed -> parsed.Encoding

        /// Safely obtains the content disposition header value.
        static member private TryGetContentDisposition(section : MultipartSection) =
            match ContentDispositionHeaderValue.TryParse(StringSegment(section.ContentDisposition)) with
            | false, _     -> None
            | true, parsed -> Some parsed

        /// Streams with a size check to avoid unbounded memory growth.
        /// Streams the current section asynchronously with a specified maximum size.
        ///
        /// - `ct`: A `CancellationToken` to observe while waiting for the task to complete.
        /// - `budget`: The shared maximum size budget for the multipart request.
        member private x.StreamSectionAsync(ct : CancellationToken, budget : MultipartSizeBudget) =
            task {
                match MultipartSection.TryGetContentDisposition(x) with
                | Some cd when cd.IsFileDisposition() && cd.FileName.HasValue && cd.Name.HasValue  ->

                    let str = new MemoryStream() // cannot be disposed until the FormFile is fully read
                    let mutable transferred = false

                    try
                        do! copySectionAsync x.Body str budget ct

                        let file = new FormFile(str, int64 0, str.Length, cd.Name.Value, cd.FileName.Value)

                        // necessary to prevent null reference exception when setting
                        // properties below. See:
                        // https://github.com/dotnet/aspnetcore/blob/ca2238e75173d1f04ff0664c53dc443716a01b9d/src/Http/Http/src/FormFile.cs#L48
                        file.Headers <- new HeaderDictionary()
                        file.ContentType <- x.ContentType
                        file.ContentDisposition <- x.ContentDisposition

                        transferred <- true
                        return FormFileData file
                    finally
                        if not transferred then
                            str.Dispose()

                | Some cd when cd.IsFormDisposition() && cd.Name.HasValue ->
                    let key = HeaderUtilities.RemoveQuotes(cd.Name).Value
                    let encoding = MultipartSection.GetEncodingFromContentType(x)
                    use str = new MemoryStream()
                    do! copySectionAsync x.Body str budget ct
                    str.Position <- 0L
                    use reader = new StreamReader(str, encoding, true, 8192, true)
                    let! requestValue = reader.ReadToEndAsync()

                    return FormValueData (key, requestValue)

                | Some _
                | None ->
                    return NoMultipartData
            }

    type MultipartReader with
        /// Streams the multipart sections and accumulates form values and files into an `IFormCollection`.
        ///
        /// - `ct`: A `CancellationToken` to observe while waiting for the task to complete.
        /// - `maxSize`: The maximum total size, in bytes, allowed for the multipart request.
        member x.StreamSectionsAsync(ct : CancellationToken, ?maxSize : int64) =
            task {
                let formData = new KeyValueAccumulator()
                let formFiles = new FormFileCollection()
                let budget = MultipartSizeBudget(defaultArg maxSize DefaultMaxSize)

                let mutable shouldContinue = true

                while shouldContinue do
                    let! section = x.ReadNextSectionAsync(ct)

                    match isNull section with
                    | true ->
                        shouldContinue <- false

                    | false ->
                        let! sectionData = section.StreamSectionAsync(ct, budget)

                        match sectionData with
                        | FormFileData file -> formFiles.Add(file)
                        | FormValueData (key, value) -> formData.Append(key, value)
                        | NoMultipartData -> shouldContinue <- false

                let formCollection = FormCollection(formData.GetResults(), formFiles) :> IFormCollection
                return formCollection
            }

    type HttpRequest with
        member private x.BufferFormAsync(ct : CancellationToken, maxSize : int64) : Task<IFormCollection>  =
            task {
                use str = new MemoryStream()
                let mutable bytesRead = 0L
                let buffer = Array.zeroCreate 65536 // 64KB chunks
                let mutable shouldRead = true

                while shouldRead do
                    let! count = x.Body.ReadAsync(buffer, 0, buffer.Length, ct)
                    match count with
                    | 0 -> shouldRead <- false
                    | n ->
                        bytesRead <- bytesRead + int64 n
                        if bytesRead > maxSize then
                            raise (InvalidOperationException $"Form exceeds maximum size of {maxSize} bytes")
                        do! str.WriteAsync(buffer, 0, n, ct)

                str.Position <- 0L

                let reader = new FormReader(str, Encoding.UTF8)
                let! values = reader.ReadFormAsync(ct)

                return FormCollection(values) :> IFormCollection
            }

        /// Determines if the content type contains multipart data.
        member internal x.IsMultipart () : bool =
            x.ContentType.IndexOf("multipart/", StringComparison.OrdinalIgnoreCase) >= 0

        member private x.GetBoundary() =
            // Content-Type: multipart/form-data; boundary="----WebKitFormBoundarymx2fSWqWSd0OxQqq"
            // The spec at https://tools.ietf.org/html/rfc2046#section-5.1 states that 70 characters is a reasonable limit.
            let lengthLimit = 70
            let contentType = MediaTypeHeaderValue.Parse(StringSegment(x.ContentType))
            let boundary = HeaderUtilities.RemoveQuotes(contentType.Boundary).Value;
            match boundary with
            | b when isNull b -> None
            | b when b.Length > lengthLimit -> None
            | b -> Some b

        /// Attempts to stream the HttpRequest body into an IFormCollection.
        ///
        /// - `ct`: A `CancellationToken` to observe while waiting for the task to complete.
        /// - `maxFileSize`: The maximum total size, in bytes, allowed for the form body.
        member x.StreamFormAsync (ct : CancellationToken, ?maxFileSize : int64) : Task<IFormCollection> =
            task {
                let mfs = defaultArg maxFileSize DefaultMaxSize
                if x.IsMultipart() then
                    match x.GetBoundary() with
                    | Some boundary ->
                        let multipartReader = new MultipartReader(boundary, x.Body)
                        return! multipartReader.StreamSectionsAsync(ct, mfs)

                    | None ->
                        return FormCollection.Empty
                else
                    return! x.BufferFormAsync(ct, mfs)
            }
