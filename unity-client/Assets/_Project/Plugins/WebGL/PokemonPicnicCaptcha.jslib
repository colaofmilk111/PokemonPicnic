mergeInto(LibraryManager.library, {
  PP_StartCaptcha: function (verifyUrlPtr, gameObjectNamePtr, callbackMethodPtr) {
    var verifyUrl = UTF8ToString(verifyUrlPtr);
    var gameObjectName = UTF8ToString(gameObjectNamePtr);
    var callbackMethod = UTF8ToString(callbackMethodPtr);

    var overlay = document.createElement("div");
    overlay.id = "pokemonpicnic-captcha-overlay";
    overlay.style.position = "fixed";
    overlay.style.inset = "0";
    overlay.style.zIndex = "999999";
    overlay.style.background = "rgba(0,0,0,0.45)";
    overlay.style.display = "flex";
    overlay.style.alignItems = "center";
    overlay.style.justifyContent = "center";

    var panel = document.createElement("div");
    panel.style.width = "min(440px, 92vw)";
    panel.style.height = "min(520px, 88vh)";
    panel.style.background = "#fff";
    panel.style.borderRadius = "8px";
    panel.style.boxShadow = "0 16px 48px rgba(0,0,0,0.25)";
    panel.style.overflow = "hidden";
    panel.style.position = "relative";

    var close = document.createElement("button");
    close.textContent = "×";
    close.style.position = "absolute";
    close.style.top = "8px";
    close.style.right = "10px";
    close.style.zIndex = "2";
    close.style.border = "0";
    close.style.background = "transparent";
    close.style.fontSize = "28px";
    close.style.cursor = "pointer";
    close.onclick = function () {
      cleanup("");
    };

    var iframe = document.createElement("iframe");
    iframe.src = verifyUrl;
    iframe.style.width = "100%";
    iframe.style.height = "100%";
    iframe.style.border = "0";

    function onMessage(ev) {
      var data = ev.data || {};
      if (data.type !== "pokemonpicnic_captcha") return;
      cleanup(data.riskTicket || "");
    }

    function cleanup(ticket) {
      window.removeEventListener("message", onMessage);
      if (overlay.parentNode) overlay.parentNode.removeChild(overlay);
      SendMessage(gameObjectName, callbackMethod, ticket || "");
    }

    window.addEventListener("message", onMessage);
    panel.appendChild(close);
    panel.appendChild(iframe);
    overlay.appendChild(panel);
    document.body.appendChild(overlay);
  }
});
