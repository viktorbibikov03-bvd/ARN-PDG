local vcps = snapshot.GetObjects('VoltageControlPoint')
local result = { vcpCount = #vcps, vcp = {} }

for i = 1, #vcps do
    local limitSets = {}
    local point = vcps[i]

    for _, ls in pairs(point.VCLimitSets or {}) do
        local month = ls.Month
        local span = ls.VCTimeSpan
        local period = span and span.VCValidityPeriod
        local zone = span and span.VCTimeZone

        table.insert(limitSets, {
            uid = ls.Uid,
            uMax = ls.uMax,
            uMin = ls.uMin,
            year = month and month.Year and month.Year.number,
            month = month and month.number,
            dayType = ls.DayType and ls.DayType.name,
            timeZoneName = zone and zone.name,
            timeSpan = span and {
                startTime = span.startTime,
                endTime = span.endTime,
                description = span.description,
                validityPeriod = period and {
                    startDate = period.startDate,
                    endDate = period.endDate
                }
            }
        })
    end

    result.vcp[i] = {
        name = point.name,
        uid = point.uid,
        limitSetsCount = #limitSets,
        limitSets = limitSets
    }
end

out.AddRecord(result)
