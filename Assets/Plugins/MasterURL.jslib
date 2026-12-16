mergeInto(LibraryManager.library, {
    // Returns the query parameters the game was opened with, as a JSON object string, plus "fdSource": which document
    // supplied them. Sources, in order (everything is available the moment the document is created; nothing in the
    // browser fills it in later, so the game reads at several checkpoints only to survive a page that changes):
    //  1. The game document's own URL: a top-level page, a direct link to the game files, or a host page that forwards
    //     its query string into the iframe src (fdSource "page").
    //  2. When its own URL carries neither surveyID nor userID: document.referrer - the embedding page of an iframe
    //     (the itch.io page embeds the game from html-classic.itch.zone; fdSource "referrer") or the page that opened
    //     the game as a top-level pop-out / new tab (fdSource "referrer-toplevel"). This is the original (2024-12)
    //     approach. It works because itch.io sends "Referrer-Policy: no-referrer-when-downgrade", so browsers that
    //     honour that policy pass the full page URL, query included. Browsers that trim cross-site referrers to the
    //     origin pass no parameters ("referrer-without-ids"), and the game then keeps its placeholder IDs.
    // Never throws: a missing referrer or an unparsable URL yields no parameters instead of a JavaScript error.
    GetCurrentUrl: function () {
        // Parameter names are matched case-insensitively and handed to the game under their canonical names
        // (surveyID, userID): a link typed as surveyid / userId / SURVEYID used to arrive under a key the game never read,
        // and a framed game then ignored the embedding page's IDs altogether. Every other parameter keeps its own name.
        var CANONICAL = { surveyid: "surveyID", userid: "userID" };
        function readParams(url) {
            var out = {};
            if (!url) {
                return out;
            }
            try {
                new URL(url).searchParams.forEach(function (value, key) {
                    var canonical = CANONICAL[key.toLowerCase()] || key;
                    if (!Object.prototype.hasOwnProperty.call(out, canonical) || !out[canonical]) {
                        out[canonical] = value; // first non-empty occurrence wins
                    }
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
            if (hasSurveyIds(own)) {
                result = own;
                source = "page";
            } else {
                // The game document's own URL carries no IDs. Both the embedding page (iframe) and the page that opened
                // the game (a pop-out or new tab: the game is then a top-level document) are in document.referrer.
                var opener = readParams(document.referrer);
                if (hasSurveyIds(opener)) {
                    result = opener;
                    source = framed ? "referrer" : "referrer-toplevel";
                } else {
                    result = own;
                    source = document.referrer ? "referrer-without-ids" : (framed ? "no-referrer" : "page-without-ids");
                }
            }
        } catch (e) {
            result = {};
            source = "error";
        }
        result.fdSource = source; // tells the game which document supplied the parameters

        var jsonString = "{}";
        try {
            jsonString = JSON.stringify(result);
        } catch (e) {
            jsonString = "{}";
        }
        // Only the source and the parameter names are logged: the identifiers belong to the participant.
        console.log("GetCurrentUrl (" + source + "): parameters=[" + Object.keys(result).filter(function (k) { return k !== "fdSource"; }).join(",") + "]");
        var length = lengthBytesUTF8(jsonString) + 1;
        var buffer = _malloc(length);
        stringToUTF8(jsonString, buffer, length);
        return buffer;
    },

    // TEST MODE ONLY (called only from Development builds): the local redirect probe URL that the test page set in
    // window.__fdRedirectProbe, or "" when none or when it is not a plain http://127.0.0.1 or http://localhost URL.
    FD_GetRedirectProbe: function () {
        var value = "";
        try {
            var candidate = String(window.__fdRedirectProbe || "");
            if (/^http:\/\/(127\.0\.0\.1|localhost)(:\d+)?\//.test(candidate)) {
                value = candidate;
            }
        } catch (e) {
            value = "";
        }
        var length = lengthBytesUTF8(value) + 1;
        var buffer = _malloc(length);
        stringToUTF8(value, buffer, length);
        return buffer;
    },
});
