// Unit test for Assets/Plugins/MasterURL.jslib GetCurrentUrl (survey identifiers from the page URL), no browser needed:
//   node tools/webgl_test/test_survey_bridge.js
// The library function runs exactly as shipped inside a vm context with minimal Emscripten and DOM stand-ins.
const fs = require("fs");
const path = require("path");
const vm = require("vm");

const source = fs.readFileSync(process.env.JSLIB || path.join(__dirname, "..", "..", "Assets", "Plugins", "MasterURL.jslib"), "utf8");

function run({ href, referrer = "", framed = false }) {
  let library = null;
  let result = null;
  const win = {};
  win.self = win;
  win.top = framed ? {} : win;
  const context = {
    LibraryManager: { library: null },
    mergeInto: (_m, lib) => { library = lib; },
    URL, console: { log() {} },
    lengthBytesUTF8: (s) => Buffer.byteLength(s),
    _malloc: () => 0,
    stringToUTF8: (s) => { result = s; },
    window: win,
    document: { location: { href }, referrer },
  };
  context.LibraryManager.library = null;
  vm.createContext(context);
  vm.runInContext(source, context);
  library.GetCurrentUrl();
  return JSON.parse(result);
}

let failures = 0;
function check(name, actual, expected) {
  const ok = JSON.stringify(actual) === JSON.stringify(expected);
  console.log((ok ? "PASS " : "FAIL ") + name + (ok ? "" : "  got " + JSON.stringify(actual)));
  if (!ok) failures++;
}

const G = "https://html-classic.itch.zone/html/1/index.html";
const P = "https://liadn7.itch.io/fair-division-2d";
check("top-level page query", run({ href: G + "?surveyID=S_A&userID=U_A" }), { surveyID: "S_A", userID: "U_A" });
check("case-insensitive names (top level)", run({ href: G + "?SURVEYID=S_B&userid=U_B" }), { surveyID: "S_B", userID: "U_B" });
check("case-insensitive names (referrer)", run({ href: G, referrer: P + "?surveyId=S_C&UserId=U_C", framed: true }), { surveyID: "S_C", userID: "U_C" });
check("framed, own URL wins", run({ href: G + "?surveyID=S_D&userID=U_D", referrer: P + "?surveyID=X&userID=Y", framed: true }), { surveyID: "S_D", userID: "U_D" });
check("framed, referrer with full URL", run({ href: G, referrer: P + "?surveyID=S_E&userID=U_E", framed: true }), { surveyID: "S_E", userID: "U_E" });
check("framed, referrer trimmed to origin: nothing", run({ href: G, referrer: "https://liadn7.itch.io/", framed: true }), {});
check("framed, empty referrer: nothing, no exception", run({ href: G, referrer: "", framed: true }), {});
check("unparsable referrer: nothing, no exception", run({ href: G, referrer: "not a url", framed: true }), {});
check("encoding decoded exactly once", run({ href: G + "?surveyID=S%201%26x&userID=u%2B1" }), { surveyID: "S 1&x", userID: "u+1" });
check("other parameters pass through", run({ href: G + "?a=1&surveyID=S_F&userID=U_F" }), { a: "1", surveyID: "S_F", userID: "U_F" });
check("empty duplicate does not hide the value", run({ href: G + "?surveyID=&surveyid=S_G&userID=U_G" }), { surveyID: "S_G", userID: "U_G" });
check("no parameters", run({ href: G }), {});

if (failures) { console.log(failures + " FAILED"); process.exit(1); }
console.log("ALL PASSED");
