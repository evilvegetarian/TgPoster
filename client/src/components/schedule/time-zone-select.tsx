import {
    Select,
    SelectContent,
    SelectGroup,
    SelectItem,
    SelectLabel,
    SelectTrigger,
    SelectValue,
} from "@/components/ui/select.tsx";
import {
    formatTimeZoneLabel,
    isPresetTimeZone,
    isValidTimeZone,
    TIME_ZONE_PRESETS,
    TIME_ZONE_REGIONS,
} from "@/utils/timezones.ts";

interface TimeZoneSelectProps {
    value: string;
    onValueChange: (value: string) => void;
    disabled?: boolean;
    id?: string;
    className?: string;
}

export function TimeZoneSelect({
    value,
    onValueChange,
    disabled,
    id,
    className,
}: TimeZoneSelectProps) {
    const showCustomOption = !!value && !isPresetTimeZone(value) && isValidTimeZone(value);

    return (
        <Select value={value} onValueChange={onValueChange} disabled={disabled}>
            <SelectTrigger id={id} className={className}>
                <SelectValue placeholder="Выберите часовой пояс"/>
            </SelectTrigger>
            <SelectContent className="max-h-80">
                {showCustomOption && (
                    <SelectGroup>
                        <SelectLabel>Текущий</SelectLabel>
                        <SelectItem value={value}>{formatTimeZoneLabel(value)}</SelectItem>
                    </SelectGroup>
                )}

                {TIME_ZONE_REGIONS.map((region) => (
                    <SelectGroup key={region.code}>
                        <SelectLabel>{region.title}</SelectLabel>
                        {TIME_ZONE_PRESETS
                            .filter((preset) => preset.regionCode === region.code)
                            .map((preset) => (
                                <SelectItem key={preset.ianaId} value={preset.ianaId}>
                                    {formatTimeZoneLabel(preset.ianaId)}
                                </SelectItem>
                            ))}
                    </SelectGroup>
                ))}

                <SelectGroup>
                    <SelectLabel>Общие</SelectLabel>
                    <SelectItem value="UTC">UTC</SelectItem>
                </SelectGroup>
            </SelectContent>
        </Select>
    );
}
