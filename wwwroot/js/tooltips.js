document.addEventListener('mousemove', (e) => {
    if (!e.target.matches('[data-tooltip]')) {
        return;
    }

    tooltip2.call(this, e.target, e);
});

async function tooltip2(el, event, tooltipElement){
    if (document.getElementById("tooltipToggle")){
        if (!document.getElementById("tooltipToggle").checked){
            return;
        }
    }

    var tooltipSetting = localStorage.getItem("tooltipToggle");
    if (tooltipSetting != null && tooltipSetting == 0)
        return;

    el.addEventListener("mouseout", hideTooltip2, el);
    el.addEventListener("click", hideTooltip2, el);

    const tooltipType = el.dataset.tooltip;
    const tooltipTargetValue = el.dataset.id;
    let tooltipDiv = tooltipElement || document.getElementById("wtTooltip");
    let defaultTooltipHTML = "<div id='tooltip'><div class='tooltip-icon' style='display: none'></div><div class='tooltip-desc'>Generating tooltip..</div></div></div>";
    let needsRefresh = false;

    if (!tooltipDiv) {
        // Tooltip div does not exist yet, create!
        tooltipDiv = document.createElement("div");
        tooltipDiv.dataset.type = tooltipType;
        tooltipDiv.dataset.id = tooltipTargetValue;
        tooltipDiv.innerHTML = defaultTooltipHTML;
        tooltipDiv.style.position = "absolute";
        tooltipDiv.style.top = event.pageY + "px";

        tooltipDiv.style.left = event.pageX + "px";
        tooltipDiv.style.zIndex = 1100;
        tooltipDiv.style.display = "block";
        tooltipDiv.id = "wtTooltip";
        tooltipDiv.classList.add('wt-tooltip');

        if (tooltipType == "spell" || tooltipType == "item"){
            tooltipDiv.querySelector(".tooltip-icon").style.display = 'block';
        }
        needsRefresh = true;
        document.body.appendChild(tooltipDiv);
    } else {
        tooltipDiv.style.display = "block";
        tooltipDiv.style.top = (event.pageY + 5) + "px";
        tooltipDiv.style.left = (event.pageX + 5) + "px";

        if (tooltipTargetValue != tooltipDiv.dataset.id || tooltipType != tooltipDiv.dataset.type){
            tooltipDiv.innerHTML = defaultTooltipHTML;
            tooltipDiv.dataset.type = tooltipType;
            tooltipDiv.dataset.id = tooltipTargetValue;

            if (tooltipType == "spell" || tooltipType == "item"){
                tooltipDiv.querySelector(".tooltip-icon").style.display = 'block';
            }

            needsRefresh = true;
        }

        repositionTooltip(tooltipDiv);
    }

    if ((event.pageX + 400) > window.innerWidth) {
        tooltipDiv.style.left = ((event.pageX + 5) - 400) + "px";
    }

    if (needsRefresh){
        let localBuild = "";

        if ('build' in el.dataset){
            localBuild = el.dataset.build;
        } else if (typeof build !== 'undefined') {
            localBuild = build;
        } else {
            const response = await fetch("/casc/buildname");
            localBuild = await response.text();
        }

        if (tooltipType == 'spell'){
            generateSpellTooltip(tooltipTargetValue, tooltipDiv);
        } else if (tooltipType == 'item'){
            generateItemTooltip(tooltipTargetValue, tooltipDiv);
        } else if (tooltipType == 'fk') {
            if (el.dataset.fk == "FileData::ID") {
                generateFileTooltip(tooltipTargetValue, tooltipDiv);
            } else {
                generateFKTooltip(el.dataset.fk, tooltipTargetValue, tooltipDiv, localBuild);
            }
        } else if (tooltipType == 'file') {
            generateFileTooltip(tooltipTargetValue, tooltipDiv);
        } else if (tooltipType == 'wex') {
            generateWExTooltip(tooltipTargetValue, tooltipDiv);
        } else if (tooltipType == "flags") {
            if (el.dataset.overrideflag != null) {
                generateFlagsTooltip(el.dataset.table, el.dataset.col, tooltipTargetValue, tooltipDiv, el.dataset.overrideflag);
            } else {
                generateFlagsTooltip(el.dataset.table, el.dataset.col, tooltipTargetValue, tooltipDiv);
            }
        } else {
            console.log("Unsupported tooltip type " + tooltipType);
            return;
        }
    }
}

function hideTooltip2(){
    if (document.getElementById("keepTooltips")){
        if (document.getElementById("keepTooltips").checked){
            return;
        }
    }

    if (document.getElementById("wtTooltip")){
        document.getElementById("wtTooltip").style.display = "none";
    }

    return true;
}

function generateItemTooltip(id, tooltip, useHotfixes = false) {
    console.log("Generating item tooltip for " + id);

    const tooltipIcon = tooltip.querySelector(".tooltip-icon");
    const tooltipDesc = tooltip.querySelector(".tooltip-desc");

    Promise.all([
        fetch("/dbc/tooltip/item/" + id + "?useHotfixes=" + useHotfixes),
    ])
        .then(function (responses) {
            return Promise.all(responses.map(function (response) {
                if (tooltipDesc == undefined) {
                    console.log("Tooltip closed before rendering finished, nevermind");
                    return;
                }
                return response.json();
            })).catch(function (error) {
                console.log("An error occurred retrieving data to generate the tooltip: " + error);
                tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
            });
        }).then(function (data) {
            if (tooltipDesc == undefined) {
                console.log("Tooltip closed before rendering finished, nevermind");
                return;
            }

            const calcData = data[0]; // Calculated on server
            if (calcData.status && calcData.status != 200) {
                tooltipDesc.innerHTML = "Item either not found or another error occurred (" + calcData.status + ")";
                return;
            }
            let tooltipTable = "<table class='tooltip-table'><tr><td><h2 class='q" + calcData["overallQualityID"] + "'>" + calcData["name"] + "</h2></td><td class='right'><img style='max-height: 24px;' src='/img/exp/" + calcData["expansionID"] + ".webp'></td></tr>";
            if (calcData["itemLevel"] != 0) tooltipTable += "<tr><td class='yellow'>Item Level " + calcData["itemLevel"] + "</td></tr>";

            var itemType = enumMap.get("itemsparse.InventoryType")[calcData["inventoryType"]].name;
            var itemClassName = conditionalEnums.get("item.SubclassID")[calcData['classID']][1][calcData['subClassID']].name;
            tooltipTable += "<tr><td>" + itemType + "</td><td class='right'>" + itemClassName + "</td></tr>";

            if (calcData["classID"] == 2 && calcData["hasSparse"] == true) {
                tooltipTable += "<tr><td><span class='mindmg'>" + calcData["minDamage"] + "</span> - <span class='maxdmg'>" + calcData["maxDamage"] + "</span> Damage</td><td class='right'>Speed <span class='speed'>" + calcData["speed"] + "</span></td></tr>";
                tooltipTable += "<tr><td>(<span class='dps'>" + calcData["dps"] + "</span> damage per second)</td></tr>";
            }

            if (calcData["itemEffects"] != undefined) {
                let itemEffectTriggerTypeEnum = enumMap.get("itemeffect.TriggerType");

                for (let i = 0; i < calcData["itemEffects"].length; i++) {
                    let itemEffect = calcData["itemEffects"][i];
                    let itemEffectTriggerName = "Unknown trigger " + itemEffect["triggerType"];
                    if (itemEffectTriggerTypeEnum[itemEffect["triggerType"]] !== undefined)
                        itemEffectTriggerName = itemEffectTriggerTypeEnum[itemEffect["triggerType"]].name;
                    
                    tooltipTable += "<tr><td colspan='2'>" + itemEffectTriggerName + ": ";
                     if(itemEffect["spell"]["name"] != ""){
                     	tooltipTable += " <b>" + itemEffect["spell"]["name"] + "</b>";
                     }

                    if (itemEffect["spell"]["description"] != null) {
                        tooltipTable += "<span id='spelldesc-" + itemEffect["spell"]["spellID"] + "'><br>" + itemEffect["spell"]["description"] + "</span>";
                        fetch("/dbc/tooltip/spell/" + itemEffect["spell"]["spellID"] + "?itemID=" + id)
                            .then(function (spellResponse) {
                                return spellResponse.json();
                            }).then(function (data) {
                                var spellDescHolder = document.getElementById("spelldesc-" + data["spellID"]);
                                if (data["description"] != null) {
                                    if (spellDescHolder) {
                                        spellDescHolder.innerHTML = "<br>" + data["description"].replace("\n", "<br><br>");
                                    }
                                } else {
                                    if (spellDescHolder) {
                                        spellDescHolder.innerHTML = "No description for spell " + data["spellID"];
                                    }
                                }
                            }).catch(function (error) {
                                console.log("An error occurred retrieving data to generate spell description: " + error);
                            });

                    } else {
                        tooltipTable += " SpellID #" + itemEffect["spell"]["spellID"];
                    }

                    tooltipTable += "</td></tr>";
                }
            }

            let hasStats = false;
            if (calcData["hasSparse"] == true && calcData["stats"] != null && calcData["stats"].length > 0) {
                hasStats = true;
                for (let statIndex = 0; statIndex < calcData["stats"].length; statIndex++) {
                    var stat = calcData["stats"][statIndex];

                    if (stat["isCombatRating"]) {
                        tooltipTable += "<tr><td class='q2'>+" + stat["value"] + " " + itemPrettyStatType[stat["statTypeID"]] + "</td></tr>";
                    } else {
                        tooltipTable += "<tr><td>+" + stat["value"] + " " + itemPrettyStatType[stat["statTypeID"]] + "</td></tr>";
                    }
                }
            }

            if (calcData["requiredLevel"] > 1) { tooltipTable += "<tr><td>Requires Level " + calcData["requiredLevel"] + "</td></tr>"; }

            if (calcData["flavorText"] != null && calcData["flavorText"] != "") {
                tooltipTable += "<tr><td class='yellow'>\"" + calcData["flavorText"] + "\"</td></tr>";
            }

            if (hasStats) {
                tooltipTable += "<tr><td class='yellow'><i>Still WIP, stats might be inaccurate.</i></td></tr>";
            }

            tooltipTable += "</table>";

            tooltipDesc.innerHTML = tooltipTable;

            if (calcData["iconFileDataID"] != 0) {
                tooltipIcon.innerHTML = '<img src="/casc/blp2png?filedataid=' + calcData["iconFileDataID"] + '">';
            }

            repositionTooltip(tooltip);
        }).catch(function (error) {
            console.log("An error occurred retrieving data to generate the tooltip: " + error);
            console.log(error);
            tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
        });
}

function generateSpellTooltip(id, tooltip) {
    console.log("Generating spell tooltip for " + id);

    const tooltipIcon = tooltip.querySelector(".tooltip-icon");
    const tooltipDesc = tooltip.querySelector(".tooltip-desc");

    Promise.all([
        fetch("/dbc/tooltip/spell/" + id),
    ])
        .then(function (responses) {
            return Promise.all(responses.map(function (response) {
                if (tooltipDesc == undefined) {
                    console.log("Tooltip closed before rendering finished, nevermind");
                    return;
                }
                return response.json();
            })).catch(function (error) {
                console.log("An error occurred retrieving data to generate the tooltip: " + error);
                tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
            });
        }).then(function (data) {
            if (tooltipDesc == undefined) {
                console.log("Tooltip closed before rendering finished, nevermind");
                return;
            }

            const calcData = data[0];

            if (calcData["name"] == null) {
                calcData["name"] = "Unknown spell";
                calcData["description"] = "It is possible this spell was added through hotfixes or is entirely unavailable in the client.";
            }

            tooltipDesc.innerHTML = "<h2>" + calcData["name"] + "</h2>";
            if (calcData["description"] != null) {
                tooltipDesc.innerHTML += "<p class='yellow'>" + calcData["description"].replace("\n", "<br><br>");
            }
            tooltipIcon.innerHTML = '<img style="max-width: 200px;" src="/casc/blp2png?filedataid=' + calcData["iconFileDataID"] + '">';
        }).catch(function (error) {
            console.log("An error occurred retrieving data to generate the tooltip: " + error);
            tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
        });
}

async function generateFKTooltip(targetFK, value, tooltip, build)
{
    console.log("Generating foreign key tooltip for " + value);

    let useHotfixes = false;
    if (typeof Settings !== 'undefined' && Settings.useHotfixes != undefined && Settings.useHotfixes)
        useHotfixes = true;

    if (parseInt(build.split('.')[0]) > 6 && targetFK == "SoundEntries::ID")
        targetFK = "soundkit::ID";

    const collapsedFKs = ["playercondition::id", "holidays::id", "spellchaineffects::id", "spellvisual::id", "soundkitadvanced::id"];

    const tooltipIcon = tooltip.querySelector(".tooltip-icon");
    const tooltipDesc = tooltip.querySelector(".tooltip-desc");

    const explodedTargetFK = targetFK.split("::");
    const table = explodedTargetFK[0].toLowerCase();
    let col = explodedTargetFK[1];

    if (col == "id")
        col = "ID";

    Promise.all([
        fetch("/dbc/peek/" + table + "?build=" + build + "&col=" + col + "&val=" + value + "&useHotfixes=" + useHotfixes),
    ])
        .then(function (responses) {
            return Promise.all(responses.map(function (response) {
                if (tooltipDesc == undefined) {
                    console.log("Tooltip closed before rendering finished, nevermind");
                    return;
                }
                return response.json();
            })).catch(function (error) {
                console.log("An error occurred retrieving data to generate the tooltip: " + error);
                tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
            });
        }).then(async function (data) {
            if (tooltipDesc == undefined) {
                console.log("Tooltip closed before rendering finished, nevermind");
                return;
            }

            var json = data[0];
            let tooltipTable = "<table class='tooltip-table'><tr><td colspan='2'><h2 class='q2'>" + targetFK + " value " + value + "</h2></td></tr>";

            if (!json || Object.keys(json.values).length == 0) {
                if (table.toLowerCase() == "creature" && col == "ID") {
                    await fetch("/sql/getCreatureName?creatureID=" + value).then(function (response) {
                        if (response.ok) {
                            return response.text();
                        }
                        throw new Error("Failed to fetch creature name");
                    }).then(function (creatureName) {
                        tooltipTable += "<tr><td colspan='2'>No DB2 entry for Creature, known information:</td><td>";
                        json = { values: { ID: value, Name: creatureName } };
                    }).catch(function (error) {
                    });
                }

                if (!json || Object.keys(json.values).length == 0) {
                    tooltipTable += "<tr><td colspan='2'>Row not available in client DB</td><td>";
                }
            }

            if (table.toLowerCase() == "questv2" && col == "ID") {
                // augment quest tooltips with quest names
                await fetch("/sql/getQuestName?questID=" + value).then(function (response) {
                    if (response.ok) {
                        return response.text();
                    }
                    throw new Error("Failed to fetch quest name");
                }).then(function (questName) {
                    json.values["Name (not from DB2)"] = questName;
                }).catch(function (error) {
                });
            }

            Object.keys(json.values).forEach(function (key) {
                const val = json.values[key];

                if (collapsedFKs.includes(targetFK.toLowerCase()) && (val == 0 || val == -1)){
                    return;
                }

                tooltipTable += "<tr><td>" + key + "</td><td>";

                if (key.startsWith("Flags") || flagMap.has(table + "." + key)){
                    tooltipTable += "0x" + dec2hex(val);
                } else if (targetFK == "PlayerCondition::ID" && key.endsWith("Logic")){
                    tooltipTable += val + " (" + parseLogic(val) + ")";
                } else {
                    tooltipTable += val;
                }
                if (enumMap.has(table + "." + key)){
                    var enumVal = getEnum(table, key, val);
                    if (val == '0' && enumVal == "Unk"){
                        // returnVar += full[meta.col];
                    } else {
                        tooltipTable += " <i>(" + enumVal + ")</i>";
                    }
                }

                tooltipTable += "</td></tr>"
            });

            tooltipTable += "</table>";

            if (collapsedFKs.includes(targetFK.toLowerCase())) {
                tooltipTable += "<p class='yellow'>(Empty/0 values hidden for this table)</p>";
            }

            tooltipDesc.innerHTML = tooltipTable;

            repositionTooltip(tooltip);
        }).catch(function (error) {
            console.log("An error occurred retrieving data to generate the tooltip: " + error);
            tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
        });
}

function generateFileTooltip(id, tooltip)
{
    console.log("Generating file tooltip for " + id);

    //const tooltipIcon = tooltip.querySelector(".tooltip-icon img");
    const tooltipDesc = tooltip.querySelector(".tooltip-desc");

    Promise.all([
        fetch("/dbc/tooltip/file/" + id),
    ])
        .then(function (responses) {
            return Promise.all(responses.map(function (response) {
                if (tooltipDesc == undefined){
                    console.log("Tooltip closed before rendering finished, nevermind");
                    return;
                }
                return response.json();
            })).catch(function (error) {
                console.log("An error occurred retrieving data to generate the tooltip: " + error);
                tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
            });
        }).then(function (data) {
            if (tooltipDesc == undefined){
                console.log("Tooltip closed before rendering finished, nevermind");
                return;
            }

            const calcData = data[0];

            let tooltipTable = "<table class='tooltip-table'><tr><td colspan='2'><h2 class='q2'>FileDataID " + calcData["fileDataID"] + "</h2></td></tr>";
            if (calcData["filename"] != null){
                tooltipTable += "<tr><td>Filename</td><td>" + calcData["filename"];
                //if (calcData["isOfficialFilename"] == true){
                //    tooltipTable += " <img src='/img/blizz.png'>";
                //}
                tooltipTable += "</td></tr>";
            } else {
                tooltipTable += "<tr><td>Filename</td><td>Unknown</td></tr>";
            }

            if (calcData["lookup"] != null) {
                tooltipTable += "<tr><td>Lookup</td><td>" + calcData["lookup"];

                if (calcData["lookupMatch"] == "True") {
                    tooltipTable += " <span class='text-success'> (match)</span>";
                } else {
                    tooltipTable += " <span class='text-danger'> (no match)</span>";
                }

                tooltipTable += "</td></tr>";
            }

            if (calcData["type"] != null && calcData["type"] == "blp"){
                tooltipTable += "<tr><td colspan='2'><img class='tooltip-preview' src='/casc/blp2png?filedataid=" + calcData["fileDataID"] + "'></td></tr>";
            }

            tooltipDesc.innerHTML = tooltipTable;
        }).catch(function (error) {
            console.log("An error occurred retrieving data to generate the tooltip: " + error);
            tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
        });
}

function generateWExTooltip(ex, tooltip) {

    const tooltipDesc = tooltip.querySelector(".tooltip-desc");

    Promise.all([
        fetch("/dbc/tooltip/wex/" + ex),
    ])
        .then(function (responses) {
            return Promise.all(responses.map(function (response) {
                if (tooltipDesc == undefined) {
                    console.log("Tooltip closed before rendering finished, nevermind");
                    return;
                }
                return response.json();
            })).catch(function (error) {
                console.log("An error occurred retrieving data to generate the tooltip: " + error);
                tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
            });
        }).then(function (data) {
            if (tooltipDesc == undefined) {
                console.log("Tooltip closed before rendering finished, nevermind");
                return;
            }

            const calcData = data[0];

            tooltipDesc.innerHTML = data[0]["result"];
        }).catch(function (error) {
            console.log("An error occurred retrieving data to generate the tooltip: " + error);
            tooltipDesc.innerHTML = "An error occured generating the tooltip: " + error;
        });
}

function generateFlagsTooltip(table, col, value, tooltip, overrideflag) {
    const tooltipDesc = tooltip.querySelector(".tooltip-desc");
    if (BigInt === undefined) {
        tooltipDesc.innerHTML = "BigInt is not supported on this browser.";
        return;
    }

    if (value == 0) {
        tooltipDesc.innerHTML = "No flags set.";
        return;
    }

    let targetFlags = flagMap.get(table.toLowerCase() + '.' + col);
    if (overrideflag != null) {
        targetFlags = JSON.parse(overrideflag);
    }

    if (value == "-1") {
        tooltipDesc.innerHTML = "-1 usually means all flags are enabled.";
        return;
    }

    const usedFlags = [];
    for (let i = 0; i < 32; i++) {
        let toCheck = BigInt(1) << BigInt(i);
        if (BigInt(value) & toCheck) {
            if (targetFlags != null) {
                let targetFlag = targetFlags.find(f => f.value == toCheck);
                if (targetFlag !== undefined && targetFlag.value) {
                    usedFlags.push(['0x' + "" + dec2hex(toCheck, true), targetFlag.name]);
                } else {
                    usedFlags.push(['0x' + "" + dec2hex(toCheck, true), ""]);
                }
            } else {
                usedFlags.push(['0x' + "" + dec2hex(toCheck, true), ""]);
            }
        }
    }

    let tooltipContents = "<table class='tooltip-table'>";

    for (let i = 0; i < usedFlags.length; i++) {
        tooltipContents += "<tr><td><b>" + usedFlags[i][0] + "</b></td>";
        if (usedFlags[i][1] == "" || usedFlags[i][1] == null) {
            tooltipContents += "<td style='opacity: 0.6;'><i>Unknown flag</i></td>";
        } else {
            tooltipContents += "<td>" + usedFlags[i][1] + "</td>";
        }
        tooltipContents += "</tr>";
    }

    tooltipContents += "</table>";

    tooltipDesc.innerHTML = tooltipContents;
}

function repositionTooltip(tooltip){
    const tooltipRect = tooltip.getBoundingClientRect();
    if (tooltipRect.bottom > window.innerHeight){
        tooltip.style.top =  (window.innerHeight - (tooltipRect.bottom - tooltipRect.top) - 5) + "px";
    }
}

function hideTooltip(el){
    return;
    if (document.getElementById("keepTooltips")){
        if (document.getElementById("keepTooltips").checked){
            return;
        }
    }

    if (el.children.length > 0){
        for (let i = 0; i < el.children.length; i++){
            if (el.children[i].classList.contains('wt-tooltip')){
                el.removeChild(el.children[i]);
            }
        }
    }
}
