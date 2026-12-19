// Adapted from Lingyu v1.2.3 (0e61ce1), MIT. See licenses/Lingyu-MIT.txt and licenses/Opensky-MIT.txt.
const quick = (clean) => {
    const zhQuick = {
      "复制": { action: "press", text: "primary+c" }, "粘贴": { action: "press", text: "primary+v" },
      "全选": { action: "press", text: "primary+a" }, "撤销": { action: "press", text: "primary+z" },
      "查找": { action: "press", text: "primary+f" }, "新建标签页": { action: "press", text: "primary+t" },
      "下一个标签页": { action: "press", text: "ctrl+tab" }, "上一个标签页": { action: "press", text: "ctrl+shift+tab" },
      "向下滚": { action: "scroll", dy: 500 }, "向上滚": { action: "scroll", dy: -500 },
      "下一页": { action: "press", text: "pagedown" }, "上一页": { action: "press", text: "pageup" },
      "向下滚动": { action: "scroll", dy: 500 }, "往下滚": { action: "scroll", dy: 500 }, "往下滚动": { action: "scroll", dy: 500 }, "下滑": { action: "scroll", dy: 500 }, "往下翻": { action: "scroll", dy: 500 }, "向下翻": { action: "scroll", dy: 500 }, "下拉": { action: "scroll", dy: 500 },
      "向上滚动": { action: "scroll", dy: -500 }, "往上滚": { action: "scroll", dy: -500 }, "往上滚动": { action: "scroll", dy: -500 }, "上滑": { action: "scroll", dy: -500 }, "往上翻": { action: "scroll", dy: -500 }, "向上翻": { action: "scroll", dy: -500 }, "上拉": { action: "scroll", dy: -500 },
      "放大": { action: "press", text: "primary+=" }, "缩小": { action: "press", text: "primary+-" }, "重置缩放": { action: "press", text: "primary+0" },
      "翻到底": { action: "press", text: "end" }, "滚到底": { action: "press", text: "end" },
      "翻到顶": { action: "press", text: "home" }, "滚到顶": { action: "press", text: "home" },
      "回到顶部": { action: "press", text: "home" }, "到底部": { action: "press", text: "end" },
    };
    const quickKey = clean
      .replace(/^(?:好的[,，]?|嗯[,，]?|帮我|请你?|给我|麻烦|把当前|当前|把|这个)+/, "")
      .replace(/(?:一下|吧|呀|啊|一点|一些|好吗|可以吗|呢)+$/, "")
      .trim();
    if (Object.hasOwn(zhQuick, clean)) return zhQuick[clean];
    if (quickKey && Object.hasOwn(zhQuick, quickKey)) return zhQuick[quickKey];
};
module.exports = quick;
