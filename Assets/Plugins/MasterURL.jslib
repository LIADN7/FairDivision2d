mergeInto(LibraryManager.library, {
    // Returns the query parameters the game was opened with, as a JSON object string ("{}" when there are none).
    // Sources, in order:
    //  1. The game document's own URL: a top-level page, a direct link to the game files, or a host page that forwards
    //     its query string into the iframe src.
    //  2. When the game runs inside an iframe (the itch.io page embeds it from html-classic.itch.zone) and its own URL
    //     carries neither surveyID nor userID: the embedding page's URL as exposed by document.referrer. This is the
    //     original (2024-12) approach. It works because itch.io sends "Referrer-Policy: no-referrer-when-downgrade",
    //     so browsers that honour that policy pass the full page URL, query included. Browsers that trim cross-site
    //     referrers to the origin pass no parameters, and the game then keeps its placeholder IDs.
    // Never throws: a missing referrer or an unparsable URL yields "{}" instead of a JavaScript error.
    GetCurrentUrl: function () {
        function readParams(url) {
            var out = {};
            if (!url) {
                return out;
            }
            try {
                new URL(url).searchParams.forEach(function (value, key) {
                    out[key] = value;
                });
            } catch (e) {
                out = {};
            }
            return out;
        }
        function hasSurveyIds(params) {
            return !!(params.surveyID || params.userID);
        }

        var result = {};
        var source = "none";
        try {
            var framed = true;
            try {
                framed = window.self !== window.top;
            } catch (e) {
                framed = true; // cross-origin access error: we are inside a frame
            }
            var own = readParams(document.location.href);
            if (hasSurveyIds(own) || !framed) {
                result = own;
                source = "page";
            } else {
                var embedding = readParams(document.referrer);
                if (hasSurveyIds(embedding)) {
                    result = embedding;
                    source = "referrer";
                } else {
                    result = own;
                    source = document.referrer ? "referrer-without-ids" : "no-referrer";
                }
            }
        } catch (e) {
            result = {};
            source = "error";
        }

        var jsonString = "{}";
        try {
            jsonString = JSON.stringify(result);
        } catch (e) {
            jsonString = "{}";
        }
        console.log("GetCurrentUrl (" + source + "): " + jsonString);
        var length = lengthBytesUTF8(jsonString) + 1;
        var buffer = _malloc(length);
        stringToUTF8(jsonString, buffer, length);
        return buffer;
    },
});
