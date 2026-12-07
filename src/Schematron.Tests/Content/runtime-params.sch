<?xml version="1.0" encoding="UTF-8"?>
<schema xmlns="http://purl.oclc.org/dsdl/schematron">
  <title>Order Runtime Parameters</title>

  <param name="tenantId"/>
  <param name="maxTotal" value="100" as="xs:decimal"/>
  <param name="currency" value="'USD'" as="xs:string"/>
  <param name="allowZero" value="false()" as="xs:boolean"/>
  <param name="optionalNote" required="false"/>

  <let name="warningLimit" value="$maxTotal * 0.8"/>

  <pattern id="order-rules">
    <rule context="order">
      <assert test="@tenant = $tenantId">Order tenant '<value-of select="@tenant"/>' does not match expected tenant '<value-of select="$tenantId"/>'.</assert>
      <assert test="@currency = $currency">Order currency '<value-of select="@currency"/>' must be '<value-of select="$currency"/>'.</assert>
      <assert test="number(@total) &lt;= $maxTotal">Order total <value-of select="@total"/> exceeds maximum <value-of select="$maxTotal"/>.</assert>
      <assert test="$allowZero or number(@total) &gt; 0">Order total must be greater than 0 when allowZero is <value-of select="$allowZero"/>.</assert>
      <report test="number(@total) &gt; $warningLimit and number(@total) &lt;= $maxTotal">Order total <value-of select="@total"/> exceeds warning threshold <value-of select="$warningLimit"/>.</report>
    </rule>
  </pattern>
</schema>
